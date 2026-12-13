using System.Runtime.InteropServices;
using Polyphonic.Core;

namespace Polyphonic.Native;

/// <summary>
/// Low-latency Win32 winmm waveOut audio output host driving <see cref="ScdPolyphonicMixer"/>
/// at 48 kHz 16-bit stereo with automatic output-device hot-swap recovery.
/// </summary>
internal sealed unsafe class WaveOutAudioHost : IDisposable
{
    private const uint WaveMapper = unchecked((uint)-1);
    private const uint CallbackEvent = 0x00050000u;
    private const uint WhdrDone = 0x00000001u;
    private const uint WhdrPrepared = 0x00000002u;

    private const int BufferCount = 4;
    private const int FramesPerBuffer = 384; // 8 ms per buffer @ 48 kHz (total ~32 ms ring)
    private const int SamplesPerBuffer = FramesPerBuffer * ScdPolyphonicMixer.OutputChannels;
    private const int BytesPerBuffer = SamplesPerBuffer * sizeof(short);

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public nint lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public nint dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public nint lpNext;
        public nint reserved;
    }

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint waveOutOpen(
        out nint phwo,
        uint uDeviceID,
        WAVEFORMATEX* pwfx,
        nint dwCallback,
        nint dwInstance,
        uint fdwOpen);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint waveOutPrepareHeader(nint hwo, WAVEHDR* pwh, uint cbwh);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint waveOutUnprepareHeader(nint hwo, WAVEHDR* pwh, uint cbwh);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint waveOutWrite(nint hwo, WAVEHDR* pwh, uint cbwh);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint waveOutReset(nint hwo);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint waveOutClose(nint hwo);

    private readonly ScdPolyphonicMixer mixer;
    private readonly AutoResetEvent bufferEvent = new(false);
    private readonly object deviceLock = new();
    private readonly WAVEHDR*[] headers = new WAVEHDR*[BufferCount];
    private readonly short*[] pcmBuffers = new short*[BufferCount];

    private nint hWaveOut;
    private Thread? renderThread;
    private long lastReopenTick;
    private int stalledWaitCount;
    private int stopping;
    private bool buffersAllocated;
    private bool disposed;

    public WaveOutAudioHost(ScdPolyphonicMixer mixer)
    {
        this.mixer = mixer ?? throw new ArgumentNullException(nameof(mixer));
    }

    public bool IsRunning => !this.disposed && this.renderThread is { IsAlive: true } && Volatile.Read(ref this.stopping) == 0;
    public string? LastError { get; private set; }

    public bool EnsureStarted()
    {
        if (this.disposed)
            return false;

        if (this.renderThread is { IsAlive: true })
            return true;

        lock (this.deviceLock)
        {
            if (this.disposed || this.renderThread is { IsAlive: true })
                return this.renderThread is { IsAlive: true };

            this.EnsureBuffersAllocatedLocked();
            if (!this.OpenDeviceLocked())
                return false;

            Volatile.Write(ref this.stopping, 0);
            this.stalledWaitCount = 0;
            this.renderThread = new Thread(this.RenderLoop)
            {
                Name = "Polyphonic.AudioRender",
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
            };
            this.renderThread.Start();
            return true;
        }
    }

    private void EnsureBuffersAllocatedLocked()
    {
        if (this.buffersAllocated)
            return;

        for (var i = 0; i < BufferCount; i++)
        {
            var hdr = (WAVEHDR*)NativeMemory.AllocZeroed((nuint)sizeof(WAVEHDR));
            var buf = (short*)NativeMemory.AllocZeroed((nuint)BytesPerBuffer);
            hdr->lpData = (nint)buf;
            hdr->dwBufferLength = BytesPerBuffer;
            this.headers[i] = hdr;
            this.pcmBuffers[i] = buf;
        }

        this.buffersAllocated = true;
    }

    private bool OpenDeviceLocked()
    {
        if (this.hWaveOut != 0)
            return true;

        if (this.disposed || Volatile.Read(ref this.stopping) != 0)
            return false;

        var format = new WAVEFORMATEX
        {
            wFormatTag = 1, // WAVE_FORMAT_PCM
            nChannels = ScdPolyphonicMixer.OutputChannels,
            nSamplesPerSec = ScdPolyphonicMixer.OutputSampleRate,
            nBlockAlign = ScdPolyphonicMixer.OutputChannels * sizeof(short),
            nAvgBytesPerSec = ScdPolyphonicMixer.OutputSampleRate * ScdPolyphonicMixer.OutputChannels * sizeof(short),
            wBitsPerSample = 16,
            cbSize = 0,
        };

        var rc = waveOutOpen(
            out var handle,
            WaveMapper,
            &format,
            this.bufferEvent.SafeWaitHandle.DangerousGetHandle(),
            0,
            CallbackEvent);

        if (rc != 0 || handle == 0)
        {
            this.LastError = $"waveOutOpen failed (MMRESULT={rc})";
            return false;
        }

        this.hWaveOut = handle;
        for (var i = 0; i < BufferCount; i++)
        {
            var hdr = this.headers[i];
            if (hdr == null)
                continue;

            hdr->dwFlags = 0;
            hdr->dwLoops = 0;
            hdr->dwBytesRecorded = 0;
            var prepRc = waveOutPrepareHeader(this.hWaveOut, hdr, (uint)sizeof(WAVEHDR));
            if (prepRc != 0)
            {
                this.LastError = $"waveOutPrepareHeader failed (MMRESULT={prepRc})";
                this.CloseDeviceLocked();
                return false;
            }
        }

        this.LastError = null;
        return true;
    }

    private void CloseDeviceLocked()
    {
        var handle = this.hWaveOut;
        if (handle == 0)
            return;

        this.hWaveOut = 0;
        try
        {
            waveOutReset(handle);
        }
        catch
        {
            // Ignore reset errors on disconnected devices.
        }

        for (var i = 0; i < BufferCount; i++)
        {
            var hdr = this.headers[i];
            if (hdr != null && (hdr->dwFlags & WhdrPrepared) != 0)
            {
                try
                {
                    waveOutUnprepareHeader(handle, hdr, (uint)sizeof(WAVEHDR));
                }
                catch
                {
                    // Ignore unprepare errors during device teardown.
                }

                hdr->dwFlags = 0;
            }
        }

        try
        {
            waveOutClose(handle);
        }
        catch
        {
            // Ignore close errors during device teardown.
        }
    }

    private void RenderLoop()
    {
        try
        {
            this.PrimeAllBuffers();

            while (Volatile.Read(ref this.stopping) == 0)
            {
                var signaled = this.bufferEvent.WaitOne(25);
                if (Volatile.Read(ref this.stopping) != 0)
                    break;

                if (this.hWaveOut == 0)
                {
                    this.TryReopenDevice();
                    continue;
                }

                var submitted = 0;
                var writeFailed = false;
                for (var i = 0; i < BufferCount; i++)
                {
                    var hdr = this.headers[i];
                    if (hdr != null && (hdr->dwFlags & WhdrDone) != 0)
                    {
                        if (!this.FillAndSubmit(i))
                        {
                            writeFailed = true;
                            break;
                        }

                        submitted++;
                    }
                }

                if (writeFailed)
                {
                    this.TryReopenDevice();
                    continue;
                }

                if (submitted > 0 || signaled)
                {
                    this.stalledWaitCount = 0;
                }
                else if (this.mixer.TotalActiveVoices > 0)
                {
                    // If voices are playing but no WHDR_DONE arrives for ~600 ms, recover disconnected audio device.
                    this.stalledWaitCount++;
                    if (this.stalledWaitCount >= 24)
                    {
                        this.stalledWaitCount = 0;
                        this.TryReopenDevice();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            this.LastError = ex.Message;
            PluginServices.Log?.Warning(ex, "WaveOutAudioHost render loop exited with error.");
        }
    }

    private void PrimeAllBuffers()
    {
        for (var i = 0; i < BufferCount; i++)
        {
            if (Volatile.Read(ref this.stopping) != 0)
                return;

            if (!this.FillAndSubmit(i))
            {
                this.TryReopenDevice();
                return;
            }
        }
    }

    private bool FillAndSubmit(int index)
    {
        var hdr = this.headers[index];
        var buf = this.pcmBuffers[index];
        var handle = this.hWaveOut;
        if (hdr == null || buf == null || handle == 0)
            return false;

        this.mixer.RenderInterleavedInt16(new Span<short>(buf, SamplesPerBuffer));
        var rc = waveOutWrite(handle, hdr, (uint)sizeof(WAVEHDR));
        if (rc != 0)
        {
            this.LastError = $"waveOutWrite failed (MMRESULT={rc})";
            return false;
        }

        return true;
    }

    private void TryReopenDevice()
    {
        var nowTick = Environment.TickCount64;
        if (nowTick - this.lastReopenTick < 250)
            return;

        this.lastReopenTick = nowTick;

        lock (this.deviceLock)
        {
            if (Volatile.Read(ref this.stopping) != 0 || this.disposed)
                return;

            this.CloseDeviceLocked();
            if (this.OpenDeviceLocked())
            {
                PluginServices.Log?.Information("WaveOutAudioHost recovered default audio output device.");
                this.PrimeAllBuffers();
            }
        }
    }

    private void ShutdownNative()
    {
        Volatile.Write(ref this.stopping, 1);
        try
        {
            this.bufferEvent.Set();
        }
        catch
        {
            // Ignore closed event errors during teardown.
        }

        lock (this.deviceLock)
        {
            if (this.hWaveOut != 0)
            {
                try
                {
                    waveOutReset(this.hWaveOut);
                }
                catch
                {
                    // Ignore device reset failures during shutdown.
                }
            }
        }

        var thread = this.renderThread;
        this.renderThread = null;
        if (thread != null && thread.IsAlive && Thread.CurrentThread != thread)
            thread.Join(500);

        lock (this.deviceLock)
        {
            this.CloseDeviceLocked();

            for (var i = 0; i < BufferCount; i++)
            {
                if (this.pcmBuffers[i] != null)
                {
                    NativeMemory.Free(this.pcmBuffers[i]);
                    this.pcmBuffers[i] = null;
                }

                if (this.headers[i] != null)
                {
                    NativeMemory.Free(this.headers[i]);
                    this.headers[i] = null;
                }
            }

            this.buffersAllocated = false;
        }
    }

    public void Dispose()
    {
        if (this.disposed)
            return;

        this.disposed = true;
        this.ShutdownNative();
        this.bufferEvent.Dispose();
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// DdlVolumeSync
// -------------
// Restores native Windows volume control for Creative sound cards that output
// multichannel surround over S/PDIF via a real-time encoder (Dolby Digital Live /
// DTS Connect).
//
// When the encoder is active the card reports that it handles volume in hardware,
// so Windows stops applying its own gain - and the hardware ignores volume for the
// encoded digital stream. Result: the Windows volume slider does nothing.
//
// The only place volume can be applied is on the PCM *before* the encoder. Equalizer
// APO's preamp runs there. This program reads the Windows master volume/mute of the
// default render device and mirrors it into Equalizer APO's "volume.txt" include, so
// the normal slider / media keys / mute control the encoded output again.
//
// Requires: Equalizer APO installed and attached to the encoder's playback endpoint,
// with the main config.txt containing:  Include: volume.txt
//
// Config directory resolution order:
//   1. %DDLVOLUMESYNC_CONFIG_DIR% if set
//   2. <ProgramFiles>\EqualizerAPO\config   (default install location)

namespace DdlVolumeSync
{
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int NotImpl1();
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice dev);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        int OpenPropertyStore(int access, out IntPtr store);
        int GetId(out IntPtr id);
        int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr p);
        int UnregisterControlChangeNotify(IntPtr p);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float db, ref Guid ctx);
        int SetMasterVolumeLevelScalar(float scalar, ref Guid ctx);
        int GetMasterVolumeLevel(out float db);
        int GetMasterVolumeLevelScalar(out float scalar);
        int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        int SetChannelVolumeLevelScalar(uint ch, float scalar, ref Guid ctx);
        int GetChannelVolumeLevel(uint ch, out float db);
        int GetChannelVolumeLevelScalar(uint ch, out float scalar);
        int SetMute(int mute, ref Guid ctx);
        int GetMute(out int mute);
        int GetVolumeStepInfo(out uint step, out uint count);
        int VolumeStepUp(ref Guid ctx);
        int VolumeStepDown(ref Guid ctx);
        int QueryHardwareSupport(out uint mask);
        int GetVolumeRange(out float min, out float max, out float inc);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator { }

    static class Program
    {
        const int eRender = 0;
        const int eMultimedia = 1;   // follow the "multimedia" default role - what the slider drives
        const int CLSCTX_ALL = 23;
        const int PollMs = 100;

        static string VolFile;

        [STAThread]
        static int Main()
        {
            // Single instance per user session.
            using var mutex = new Mutex(true, "DdlVolumeSync_SingleInstance", out bool createdNew);
            if (!createdNew) return 0;

            string cfgDir = ResolveConfigDir();
            try { Directory.CreateDirectory(cfgDir); } catch { }
            VolFile = Path.Combine(cfgDir, "volume.txt");

            double last = double.NaN;
            int lastMute = -1;

            for (; ; )
            {
                try
                {
                    if (ReadVolume(out double db, out int mute))
                    {
                        double q = Math.Round(db * 2.0, MidpointRounding.AwayFromZero) / 2.0; // 0.5 dB steps
                        if (q != last || mute != lastMute)
                        {
                            last = q;
                            lastMute = mute;
                            string body = (mute != 0)
                                ? "# muted by Windows\r\nPreamp: -100 dB\r\n"
                                : string.Format(CultureInfo.InvariantCulture,
                                      "# Windows volume bridge (DdlVolumeSync)\r\nPreamp: {0:0.0} dB\r\n", q);
                            TryWrite(VolFile, body);
                        }
                    }
                }
                catch
                {
                    // Transient COM/IO errors (device switch, audio service restart): ignore, retry next tick.
                }
                Thread.Sleep(PollMs);
            }
        }

        static string ResolveConfigDir()
        {
            string env = Environment.GetEnvironmentVariable("DDLVOLUMESYNC_CONFIG_DIR");
            if (!string.IsNullOrWhiteSpace(env)) return env;
            string pf = Environment.GetEnvironmentVariable("ProgramW6432")
                      ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return Path.Combine(pf, "EqualizerAPO", "config");
        }

        static bool ReadVolume(out double db, out int mute)
        {
            db = 0; mute = 0;
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            object iface = null;
            IAudioEndpointVolume vol = null;
            try
            {
                en = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                if (en.GetDefaultAudioEndpoint(eRender, eMultimedia, out dev) != 0 || dev == null) return false;
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                if (dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out iface) != 0 || iface == null) return false;
                vol = (IAudioEndpointVolume)iface;
                if (vol.GetMasterVolumeLevel(out float f) != 0) return false; // dB on Windows' own taper [-x..0]
                vol.GetMute(out int m);
                db = f;
                mute = m;
                return true;
            }
            finally
            {
                if (vol != null) Marshal.ReleaseComObject(vol);
                else if (iface != null) Marshal.ReleaseComObject(iface);
                if (dev != null) Marshal.ReleaseComObject(dev);
                if (en != null) Marshal.ReleaseComObject(en);
            }
        }

        static void TryWrite(string path, string content)
        {
            try { File.WriteAllText(path, content); }
            catch { /* file briefly locked by Equalizer APO reload; next tick retries */ }
        }
    }
}

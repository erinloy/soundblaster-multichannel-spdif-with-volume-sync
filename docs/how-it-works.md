# How it works

## Background: the Creative encoder quirk

S/PDIF (optical/coax) carries only 2-channel uncompressed PCM. To deliver 5.1 over a single
S/PDIF cable, Creative cards run a **real-time encoder** (Dolby Digital Live or DTS Connect)
that compresses the multichannel mix into a Dolby Digital / DTS bitstream the receiver
decodes.

To use it you must:

- Set the card's **"Speakers"** endpoint (configured as 5.1) as the **Windows default** -
  **not** the bare "S/PDIF-Out" endpoint, which only outputs 2.0.
- Enable the encoder in the card's control panel.

When the encoder is on, the driver advertises that it handles volume in hardware
(`QueryHardwareSupport` returns volume+mute). Windows therefore defers volume to the
hardware - but the hardware does **not** attenuate the encoded digital stream. The Windows
volume slider still *moves and stores a value*, it just has no audible effect.

## The insight

You cannot change the loudness of an already-encoded bitstream. Volume has to be applied to
the **PCM, before the encoder**.

[Equalizer APO](https://equalizerapo.com/) is an Audio Processing Object (APO) that inserts
into the Windows audio engine. When attached to the encoder's playback endpoint, its
**preamp gain is applied to the multichannel PCM before Creative's encoder APO runs**. So
attenuating in Equalizer APO produces a genuinely quieter encoded output.

This ordering (Equalizer APO before the encoder) should be verified empirically on your
setup: set `Preamp: -20 dB` and confirm the output is audibly quieter while the receiver
still reports Dolby Digital 5.1. If it makes no difference, re-run Equalizer APO's
`DeviceSelector.exe` and use the **"Install as SFX/EFX"** troubleshooting mode, which places
the effect ahead of the encoder.

## The bridge

`DdlVolumeSync` is a small windowless .NET app that ties the preamp to the real Windows
volume:

1. Every 100 ms it opens the **default render device** (multimedia role) via the Core Audio
   `IMMDeviceEnumerator` / `IAudioEndpointVolume` interfaces.
2. It reads `GetMasterVolumeLevel` (the slider position expressed in dB on Windows' own
   volume taper) and `GetMute`.
3. It quantizes to 0.5 dB and, only when the value changes, writes an Equalizer APO include
   file `volume.txt`:
   - normal: `Preamp: <dB> dB`
   - muted:  `Preamp: -100 dB`
4. Equalizer APO hot-reloads the file instantly.

Because it uses Windows' native dB curve, the loudness response matches what the slider
normally feels like. The main Equalizer APO `config.txt` simply contains:

```
Include: volume.txt
```

Any EQ filters you add to `config.txt` compose on top of the volume preamp.

## The exclusive-mode pitfall

While setting the Speakers endpoint as default, playback may fail with **"another
application is using this device"** (`AUDCLNT_E_DEVICE_IN_USE`, HRESULT `0x8889000A`). This
happens when an app holds the endpoint in **exclusive / kernel-streaming mode** - commonly
an **ASIO bridge** or other pro-audio software.

Fixes:

- Close the offending app (e.g. a VB-Audio ASIO Bridge).
- For a permanent guarantee, open *Sound -> (your Speakers endpoint) -> Properties ->
  Advanced* and uncheck **"Allow applications to take exclusive control of this device."**
  This does not affect DDL/DTS encoding, which runs in shared mode.

## Notes on device enumeration

A Creative card may expose multiple "Speakers" endpoint instances (active / not-present /
unplugged) as it re-enumerates. Make sure Equalizer APO is attached to the **currently
active** Speakers endpoint - the one that becomes present when the card's output is switched
to Speakers mode with the encoder enabled. If the active instance changes, re-run
`DeviceSelector.exe`.

## Config path resolution

`DdlVolumeSync` writes to:

1. `%DDLVOLUMESYNC_CONFIG_DIR%` if set, otherwise
2. `%ProgramFiles%\EqualizerAPO\config`

## Mapping / tuning

The dB mapping lives in `Program.cs` (`ReadVolume` + the `Preamp` format). It currently uses
`GetMasterVolumeLevel` (Windows' native taper). To use a custom curve, compute the preamp dB
from `GetMasterVolumeLevelScalar` (0.0-1.0) instead and rebuild.

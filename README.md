# ATRACTool Reloaded

![Downloads](https://img.shields.io/github/downloads/XyLe-GBP/ATRACTool-Reloaded/total.svg)
[![GitHub (pre-)release](https://img.shields.io/github/release/XyLe-GBP/ATRACTool-Reloaded/all.svg)](https://github.com/XyLe-GBP/ATRACTool-Reloaded/releases)

This is a utility tool for converting Sony's ATRAC3, ATRAC3plus, and ATRAC9 (.AT3/.AT9) formats, as well as NUSound (NUB2 and NUS3BANK, which include .AT3, .AT9, and .VAG), to any compatible audio format.  

Alternatively, you can convert audio files with any supported file extension to Sony's ATRAC3, ATRAC3plus, or ATRAC9 formats  
convert them to NUSound (NUB2 or NUS3BANK format), which includes ATRAC3, ATRAC3plus, and ATRAC9 or convert them to MiniDisc or Walkman format.  

**This application is a GUI application created with the aim of making the command line tools at3tool.exe and at9tool.exe intuitive to operate.**  

**Download:**
[Release build](https://github.com/XyLe-GBP/ATRACTool-Reloaded/releases)

This application has been published and can be run without installing the .NET runtime.

※If for some reason you want to use the portable version, you will need to install the runtime.

Version 1.54 or later  
[.NET Desktop Runtime 11](https://dotnet.microsoft.com/download/dotnet/11.0)  

Version 1.38–1.53  
[.NET Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0)  
Version 1.35-1.37  
[.NET Desktop Runtime 9](https://dotnet.microsoft.com/download/dotnet/9.0)  
Version 1.30-1.34  
[.NET Desktop Runtime 8](https://dotnet.microsoft.com/download/dotnet/8.0)  
Version 1.28-1.29  
[.NET Desktop Runtime 7](https://dotnet.microsoft.com/download/dotnet/7.0)  
Version 1.27 or earlier  
[.NET Desktop Runtime 6](https://dotnet.microsoft.com/download/dotnet/6.0)  

**The SCEI ATRAC3plus Codec TOOL (at3tool.exe) uses <code>MSVCR80.DLL</code>.**  

If you encounter any errors, please install the following redistributable packages.

 [Microsoft Visual C++ 2005 SP1 Redistributable Package (x86)](http://www.microsoft.com/ja-jp/download/details.aspx?id=5638)

 [Microsoft Visual C++ 2005 SP1 Redistributable Package (x64)](http://www.microsoft.com/ja-jp/download/details.aspx?id=18471)

**The SCEI ATRAC9 Codec TOOL (at9tool.exe) uses <code>MSVCR90.DLL</code>.**  

If you encounter any errors, please install the following redistributable packages.

 [Microsoft Visual C++ 2008 Redistributable Package (x86)](http://www.microsoft.com/ja-jp/download/details.aspx?id=29)

 [Microsoft Visual C++ 2008 Redistributable Package (x64)](http://www.microsoft.com/ja-jp/download/details.aspx?id=15336)

## Details

ATRAC3 and ATRAC3plus are mainly used for PSP and PS3.  
while ATRAC9 is used for PSVita and PS4.  

**Supported file extensions:**

- .m4a (AAC, Apple Lossless)
- .aac
- .aiff
- .alac
- .flac
- .mp3
- .wma
- .opus
- .ogg (Vorbis)
- .wav (PCM)
- .at3 (ATRAC3, ATRAC3+)
- .at9 (ATRAC9)
- .nub2 (ATRAC3, ATRAC3+, VAG) (VAG format is decode only)
- .nus3bank (ATRAC3, ATRAC3+, ATRAC9)

**For MiniDisc:**

- .at3 (LP2, LP4)
- .aea (ATRAC1) (SP)

**For Walkman:**

- .oma (ATRAC3, ATRAC3+, ATRAC Advanced Lossless)
- .omg (ATRAC3, ATRAC3+)
- .kdr

**Notes on converting audio to ATRAC**

In both ATRAC3 and ATRAC9, the concept of audio channels exists.
For example, if you target a stereo WAVE file for conversion to a bitrate that the tool only supports mono, the conversion will fail.

In the case of ATRAC9, three different sampling frequencies can be specified.  
When specifying 12kHz or 24kHz, 12kHz means only 12kHz WAVE files.  

In the case of 24kHz, only 24kHz WAVE files can be specified.  
If there is no particular reason, it is recommended to convert at 48kHz.  

If an error occurs when loading ATRAC, the application settings may be inappropriate for the loaded format.  
For ATRAC3, 44100Hz is for PSP, and 48000Hz is for PS3.  
For ATRAC9, it depends on the Hz, bitrate, and number of channels.  

**How to Set Loop Point Information for ATRAC for Consoles (Sony PlayStation Series)**

You can easily configure loop point information on the application's GUI.  
Additionally, more advanced settings are possible via the configuration window. (For experienced users)  
When configuring via the configuration window, you must adhere to the specification methods for at3tool.exe and at9tool.exe.  
If not adhered to, the application will return an error.

**Important Notes Regarding NUSound (NUB2 and NUS3BANK Formats)**

Some titles developed by Namco may use nub2 or nus3bank files that contain ATRAC.  
While this application can replace the audio in these games as well, we cannot guarantee that it will work with all game titles.  
Please be aware of this.  

**About Minidisc Features**

Although the MiniDisc format supports SP, LP2, and LP4 output,  
we cannot guarantee that ATRAC files converted using this tool will play on all playback devices.

**About Playlist Features (Version 1.54 or later)**

The application includes a playlist mode for playing audio files without opening them individually.
You can add multiple audio files using drag and drop, control playback, seek through tracks, and adjust the playback volume.

**Supported file extensions in playlist mode:**

- .aea (ATRAC1)
- .dsf (DSD)
- .dff (DSDIFF, uncompressed DSD only)
- .wav (PCM)
- .flac
- .oma (ATRAC3plus)

All tracks in the playlist can also be decoded and exported as WAV files.
FFmpeg is required for DSD and ATRAC3plus OMA decoding. DST-compressed DFF files are not supported.

**About Walkman Features**

Conventional Walkman-specific features depend on the OpenMG Library.
To convert audio files using the OpenMG-based method, Sony Media Library Earth must be installed on your PC.
The Walkman format does not support setting loop point information.

Walkman features are currently still in development and do not support all functions.
Unexpected bugs and issues may exist.

**About MiniDisc SP and Walkman ATRAC3plus 352 kbps Conversion (Version 1.54 or later)**

A dedicated conversion tool is available for converting PCM WAV, FLAC, DSF, and DFF files to the following formats:

- MiniDisc SP: ATRAC1 (.aea)
- Walkman: ATRAC3plus 352 kbps (.oma)

The conversion process performs PCM preprocessing followed by a single final ATRAC encoding, avoiding intermediate ATRAC transcoding.

This feature uses atracdenc and does not require Sony Media Library Earth or the OpenMG Library.
FFmpeg is required for DSD input and ATRAC3plus 352 kbps conversion.
If FFmpeg is not installed, you can download it from the application's Tools menu.

Cover art and metadata are not copied by this dedicated conversion tool.
We cannot guarantee that the converted files will play on all MiniDisc or Walkman devices.

**Supported Language**

- English
- Japanese
- Chinese (Simplified)

※Upon request, we can also support other languages.  

**System**

This application does not support x86 (32 bit).  
(If you need x86 for some reason, please build it from the C# source code)

**Contact**

Please report bugs, feature requests, or other inquiries via issues in this repository, direct messages on X, or the contact form on our website.  
(For quick responses, we recommend X.)

**Donate**

If you enjoy this app, your donation would be a great encouragement to us and help motivate us to continue developing it.  
We look forward to receiving your donations.  
(Donations are voluntary and not required.)  
You can make a donation via the link below.  
 [Donate](https://secure.xyle-official.com/payment/donate/)

## License

MIT

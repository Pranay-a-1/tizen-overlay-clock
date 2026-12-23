# Overlay Clock

A small 24-hour clock with seconds in the top-right corner of a Samsung TV or monitor. It stays on top of other apps and of HDMI inputs, and never takes over the remote.

## Why I made it

TizenTube has a clock with seconds that I liked, but it only shows inside TizenTube. I wanted the same clock on my Samsung Smart Monitor M7 all the time: in any app, and while using the monitor with my PC.

## Install

1. Download `OverlayClock.tpk` from [Releases](../../releases) and install it with [Apps2Samsung](https://github.com/Apps2Samsung/Apps2Samsung). Use a Samsung certificate with the **Partner** option.
2. Open Overlay Clock. The clock appears.
3. Set your time zone: on a phone or computer in the same network, open `http://<TV IP>:8198/` and tap **Use this device's time zone**. TVs don't always report their own zone correctly; my monitor says Seoul, and I'm in India.

<img src="docs/settings.png" width="300" alt="The time zone page on a phone">

**To hide the clock**, open Overlay Clock again. Open it once more to bring it back.

## Start it after a power cut

A sideloaded native app like this one did not start by itself on my monitor. Installing [TizenTube Button](https://github.com/Pranay-a-1/tizentube-button) as well fixes that: it starts by itself and then opens the clock. You don't need TizenTube for this. If you never installed TizenTube, it leaves the YouTube button alone.

On my monitor the clock appears about a minute and a half after power-on.

## Tested on

**Version 1.2.0 has not been tried on a TV yet.** The version before it (1.1.0) works on my 43" Samsung Smart Monitor M7 from 2025 (LS43FM700UWXXL), over apps and over HDMI. New since then: the time zone page, which is tested on a PC but not on a TV.

The package asks for Tizen 9 or newer. If you try it, please open an issue and say which model you have and whether it worked.

## Good to know

- While the clock is showing, the TV's local API (port 8001) reports every app as `visible: false`. Tools that rely on that value will be affected; `running` stays correct.
- It uses about 20 to 50 MB of memory and redraws only the digits that change.
- The clock sends nothing to the internet. Anyone on your network can open the time zone page and change the zone.

## Build and test

You need the .NET 8 SDK with [Samsung's Tizen workload](https://github.com/Samsung/Tizen.NET).

```sh
dotnet build app -c Release   # makes the .tpk under app/bin/Release
dotnet run --project test     # tests the time zone and settings code
```

## Credits

Written with [Claude Code](https://claude.com/claude-code) for my own monitor. This is an independent project, not connected with Samsung. [MIT licence](LICENSE).

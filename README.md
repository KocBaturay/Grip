<p align="center"><img src="docs/icon.png" width="112" alt="Grip icon"></p>

<h1 align="center">Grip</h1>

<p align="center">Mouse macros and full DualSense support in one small Windows tray app.</p>

Grip replaces Razer Synapse for button macros on the Orochi V2, and gives a DualSense or DualSense Edge the things PC games usually only offer over a cable: adaptive triggers, detailed haptics, the speaker, and a connection that survives short drops.

![Controller tab](docs/controller.png)

## What it does

**Mouse**
- Shortcuts for the two side buttons and the wheel click
- Battery, DPI, polling rate and firmware of the Razer Orochi V2
- Windows pointer speed, scroll lines and pointer precision

**Controller**
- Live view of every button, stick and trigger, battery, and a graph of the connection
- Games see a virtual **DualSense** or **Xbox** controller, while the real one is hidden
- The virtual controller stays plugged in for up to 5 minutes when Bluetooth drops
- Vibration, adaptive triggers, detailed haptics (water, sand, metal...) and speaker over Bluetooth
- Light colour and brightness
- Remapping for every button, both Fn buttons, both paddles, and Fn + paddle
- Volume, media keys and Windows voice typing on any controller button
- Stick deadzones, and a profile per game that switches by itself
- An on-screen keyboard you type on with the controller
- Mouse mode: use the controller as a mouse on the desktop
- The controller's microphone, switched on only while a program listens. The light under the mute button shows it

| Feel | Mouse |
|---|---|
| ![Feel page](docs/feel.png) | ![Mouse tab](docs/mouse.png) |

## Requirements

- Windows 10 or 11, 64-bit. Everything needed to run and build Grip comes with Windows.
- The controller modes use drivers that are installed separately:

| Driver | Needed for |
|---|---|
| [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) | Xbox mode |
| [usbip-win2](https://github.com/vadimgrn/usbip-win2/releases) | DualSense mode |
| [HidHide](https://github.com/nefarius/HidHide/releases) | Hiding the real controller from games and Steam |

Mouse macros work without any of them.

## Getting started

1. Start `Grip.exe`. It lives in the tray; click the icon to open the window.
2. On the **Mouse** tab, turn on **Start with Windows**. Turn on **Run as administrator** if shortcuts should also work in admin apps such as Armoury Crate.
3. For games, open **Controller → Games** and choose what games see:
   - **Xbox** works with nearly every game.
   - **DualSense** is for games with PS5 controller support, and the only mode with adaptive triggers and detailed haptics from games.
4. Wait for **Ready**, then start the game.

Close OpenDS, DS4Windows and DSX first. If a game reacts oddly, turn off Steam Input for it.

## On-screen keyboard

The mute button opens it, unless you give that button another job on the **Buttons** page. The keyboard never takes the focus, and shows what you type.

![On-screen keyboard](docs/keyboard.png)

| Button | Does |
|---|---|
| D-pad / left stick | Move, hold to glide |
| Cross | Type |
| Square / Triangle | Backspace / Space |
| R2 or Options | Enter |
| L2 / L3 | Shift / Caps |
| L1 / R1 | Move the text cursor |
| Create | Symbols and accented letters |
| Touchpad click | Start or stop voice typing |
| R3 | Move the keyboard up or down |
| Circle | Close |

## Mouse mode

**Left Fn + right paddle** switches it on and off, or give any button **More → Mouse mode**. Games and Steam see no presses meanwhile.

| Control | Does |
|---|---|
| Left stick / touchpad | Move the pointer |
| Cross, R2 or touchpad click | Left click |
| Circle or L2 | Right click |
| Right stick | Scroll |
| D-pad | Arrow keys |
| Options / Square / Triangle | Enter / Backspace / Esc |
| Hold R1 / L1 | Slower / faster pointer |

## Voice typing

Click the touchpad while the on-screen keyboard is open, or give any button **More → Voice typing**. This is Windows' own voice typing, which has its own microphone setting: click the gear in its box and choose **Headset Microphone (DualSense Wireless Controller)** once. It needs DualSense mode, **Hide the real controller**, and microphone access in Windows' privacy settings.

## Command line

| Command | Does |
|---|---|
| `Grip.exe` | Opens the window, or brings it to the front |
| `Grip.exe --tray` | Starts in the tray |
| `Grip.exe --pad off` / `dualsense` / `xbox` | Changes what games see |
| `Grip.exe --pad keyboard` | Opens or closes the on-screen keyboard |
| `Grip.exe --map PaddleRight VolumeUp` | Gives a paddle or Fn button a ready-made job |
| `Grip.exe --quit` | Closes Grip |

## Troubleshooting

**The controller feels uneven or drops out.** Check the graph on **Controller → Games**. Wi-Fi on 2.4 GHz shares the air with Bluetooth and can cause this; switching Wi-Fi to 5 or 6 GHz fixed it on the PC Grip was made on.

**A game sees no controller, or two.** Choose a mode *before* starting the game, and keep **Hide the real controller** on.

**The light turns blue.** That is Steam. Choose a game mode, or turn off Steam Input.

**The real controller stays hidden after a crash.** Start Grip once. It remembers what it hid and undoes it.

**Logs and settings** are in `%APPDATA%\Grip`: `log.txt` for the app and mouse, `controller.log` for the controller, `config.json` for settings.

## Known limits

- Detailed haptics and the controller's speaker work over Bluetooth, not over a USB cable.
- The controller's microphone works over Bluetooth in DualSense mode only, and only while the real controller is hidden.
- Fn + face buttons or D-pad can't be remapped. The controller keeps those for switching its own profiles.
- Profiles stored on the DualSense Edge itself can't be edited.
- One controller at a time.
- Made for and tested with one Orochi V2 and one DualSense Edge.

## Building

No SDK needed. Grip compiles with the C# compiler that ships with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

`make-icon.ps1` redraws the icon.

| File | Contains |
|---|---|
| `src/Program.cs` | App, tray, settings, mouse hook, startup |
| `src/UI.cs` | Main window, drawing helpers, Mouse tab |
| `src/PadUI.cs`, `src/ButtonsPage.cs` | Controller tab |
| `src/Pad.cs` | Controller process. It runs separately, so a problem there never stops the mouse macros |
| `src/DualSense.cs` | Talking to the real controller |
| `src/VirtualPad.cs` | Virtual Xbox and DualSense controllers, hiding the real one |
| `src/Feel.cs`, `src/Sound.cs` | Vibration, triggers, light, detailed haptics, speaker |
| `src/Remap.cs` | Button remapping and deadzones |
| `src/PadKeyboard.cs` | On-screen keyboard |

## Credits

The DualSense's Bluetooth protocol is known thanks to the work of many people. These projects helped most:
[dualsense-companion](https://github.com/vingt-2/dualsense-companion),
[ds5-bt-haptics](https://github.com/yyusvf/ds5-bt-haptics) and the protocol notes of
[OpenDS](https://github.com/Jac0b-Shi/OpenDS).

Speaker sound is encoded with [Opus](https://opus-codec.org) (`lib/libopus-0.dll`, BSD licence in `lib/Opus.txt`).

Grip is a personal project. It is not made or endorsed by Sony, Razer, Microsoft or Valve.

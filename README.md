<p align="center">
  <a href="https://pocketdunk.terrizzza.com/en/"><img src=".github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, on the App Store and Google Play"></a>
</p>

<p align="center"><img src=".github/icon.png" width="112" alt="Unity Remote Player icon"></p>

<h1 align="center">Unity Remote Player</h1>

<p align="center">
  <b>Use Unity's Game tab from your browser</b>, on any device on your network<br>
  or inside your agent IDE (ADE). Free and open source.
</p>

<p align="center">
  <a href="https://unityremoteplayer.terrizzza.com/"><b>Website</b></a> · <a href="#quick-start">Quick start</a> · <a href="#embed-it-in-your-agent-ide">In your ADE</a> · <a href="#security">Security</a><br>
  <b>English</b> · <a href="README.es.md">Español</a>
</p>

<p align="center"><a href="https://unityremoteplayer.terrizzza.com/"><img src="docs/images/hero-en.webp" width="100%" alt="Use Unity's Game tab from your browser: a sample game playing in the viewer, with Play, Pause and Step in the top bar"></a></p>

It streams only the Game view and sends your input back: keyboard, mouse, multitouch and gamepad. No screen sharing, and you never have to touch Unity's window.

> [!TIP]
> **🤖 Let your AI set it up.** Open your Unity project with your coding agent (Claude Code, Codex, Cursor…) and say:
>
> ```
> Look at this repo and set it up in my Unity project: https://github.com/terrizzza/unity-remote-player
> ```
>
> [`AGENTS.md`](AGENTS.md) has the exact steps for the agent.

## Quick start

**1. Install the package** (Unity 6 or newer): *Window › Package Manager › **+** › Install package from git URL…*

```
https://github.com/terrizzza/unity-remote-player.git?path=/Packages/com.terrizzza.remoteplayer
```

**2. Turn on the Input System.** Install `com.unity.inputsystem` and set *Project Settings › Player › Active Input Handling* to **Input System Package** or **Both**.

**3. Open it in a browser:**

| Where | Address |
|---|---|
| The computer running Unity | `http://localhost:47801` |
| Any other device on the network | `http://<IP of that computer>:47801` |

*Tools › Remote Player* shows the exact address. The server starts by itself whenever Unity opens.

## Where it works

| | Made for | Tested on |
|---|---|---|
| **Unity Editor** (the server) | Unity 6 on macOS, Windows or Linux | macOS with Apple silicon. **Windows and Linux are supported in code but have not been run yet**. |
| **Viewer** | Any device with a modern browser: Windows, macOS, Linux, Android, iPhone, iPad… | Chrome and Edge on Windows 11; Chrome, Firefox and WebKit (Safari's engine, at iPhone and iPad sizes) on macOS |

The package is C# and the web client is a single page, with nothing to install on the viewing device.

## What the browser gives you

| Button | What it does |
|---|---|
| Play, Pause, Step | The same as in Unity. While scripts compile, Play waits and starts when they finish. |
| Fit to this window | The game takes the size of your window and follows it. For everybody: the last one to press it wins. Press again to go back. |
| Game view size | Unity's own resolution list. Changes it in the Editor, for everybody. |
| Picture quality | Resolution (1080p to 360p) and data limit (40 to 2 Mb/s), **for this browser only**. |
| Mouse = touch | On by default: clicks reach the game as touches. Turn it off to send a mouse. |
| Sound | Off by default, and off again on each visit because browsers require a click. |
| Editor actions | Refresh assets, save all, recompile, restart Unity. |
| Console | Unity's console: search, filters, grouping. Follows its *Clear on Play* setting. Dock it left, right, top or bottom, and drag to resize. |

Several people can watch at once. All of them can control the game.

### Embed it in your agent IDE

<p align="center"><img src="docs/images/ade-en.webp" width="100%" alt="Illustration of an agent IDE with the game in its browser panel, next to the agent's chat"></p>

The player is a normal web page, so it fits anywhere a web page does: the browser panel of an ADE (agent IDE) such as Orca or Cursor, a dashboard, or an `<iframe>`. Open `http://localhost:47801` there and play the game next to your agent, which can compile and press Play [over HTTP](#for-scripts-and-ai-agents).

```html
<iframe src="http://localhost:47801" allow="autoplay; fullscreen; gamepad"></iframe>
```

### A window of its own

To get it in a window of its own, without browser bars:

```sh
msedge --app=http://<IP>:47801                                # Windows
open -na "Google Chrome" --args --app=http://<IP>:47801       # macOS
```

## Speed

| Viewer | Picture | Up to |
|---|---|---|
| Browser on the same Mac, at `localhost` | Hardware H.264, full resolution | No limit. Measured: 120 fps, about 20 ms of delay |
| Chrome, Edge and Safari on the network | Hardware H.264, full resolution | No limit. Measured at 1080×2340: 118 fps. Chrome and Edge add about 45 ms of delay |
| Everything else: Firefox on the network, Unity on Windows or Linux | JPEG | No limit: whatever the network, the CPU and the viewer can take |

Measured on an M4 with a 1320×2868 game. If you open this same Mac's LAN address, the server sends you to `localhost`.

**Choppy over Wi-Fi?** Lower the resolution first, to 720p or 540p. Without a data limit, the server already lowers the quality when the network cannot keep up. With JPEG, a data limit is paid for in frames.

**Unity can stay covered or minimized.** While someone is watching and Unity is in the background, on Mac the package slows down the repainting of Unity's own windows, which goes back to normal when Unity comes to the front. The game's frame rate is never touched. Pressing Play or resuming no longer brings Unity to the front or restores it if minimized, on Mac, Windows or Linux.

## Input

The package creates virtual **Input System** devices: keyboard, mouse, touchscreen, gamepad, accelerometer, gyroscope and attitude sensor. `Keyboard.current`, `InputAction`, `EnhancedTouch`, uGUI with `InputSystemUIInputModule` and UI Toolkit all see them.

> [!WARNING]
> The **old Input Manager** (`Input.GetKey`, `Input.touches`, `Input.acceleration`…) cannot be injected. Code that reads it receives nothing.

## Settings

*Tools › Remote Player*. They are stored on your computer, not in the project, so they never dirty your repo.

| Setting | Default | |
|---|---|---|
| Server enabled | On | |
| Port | 47800 | Raw TCP, for [clients of your own](docs/protocol.md). The browser uses the next one, 47801. |
| PIN | None | 4 digits, optional. *Set PIN*, *Change PIN* and *Remove* are in the same window. See [Security](#security). |
| JPEG quality | 70 | The highest it may reach on the network. |
| Max width | 1280 | For network viewers that get JPEG. |

## For scripts and AI agents

From the computer running Unity, even with its window in the background or the Mac locked:

```sh
curl localhost:47801/control/status    # {"state":"editing","compiling":false,…}
curl localhost:47801/control/play      # also: stop, refresh, save, recompile, restart, quit
```

If you set a PIN, add it to each call: `curl -H 'X-Pin: 1234' localhost:47801/control/status`.

## Security

It is a development tool **for your local network**.

> [!IMPORTANT]
> **There is no PIN by default.** Anybody on the same network who opens the address can see the game and Unity's console, play, and use the Editor commands: Play, save, recompile, restart and close Unity. On a network you share with others, set a PIN.

**To set a PIN,** open *Tools › Remote Player* in Unity, type 4 digits and press *Set PIN*. *Change PIN* and *Remove* are there too. Either way, everybody connected is dropped and has to come back in.

- With a PIN, the server sends no picture, sound or console and obeys nothing until it gets it: in the browser, in clients of your own and in `/control/*`. The page that asks for it does load.
- After 5 wrong tries in a row, that address waits one minute, and twice as long after each further miss, up to an hour. 20 wrong tries within an hour, from all addresses together, close the door to addresses that had not got in before. The computer running Unity is spared from this second limit. Setting the PIN again resets it all.
- The PIN is stored on your computer in Unity's preferences, unencrypted, never in the project. The browser remembers it.
- Only private addresses can connect: LAN, link-local, loopback, and 100.64.0.0/10, which Tailscale uses.
- To use it from outside, set up a WireGuard (or Tailscale) tunnel to your network and open the same address. **Do not forward the ports on your router.**
- Traffic is not encrypted, and that includes the PIN: it stops whoever opens the address, not whoever spies on your network.
- `/control/*` only answers the computer running Unity.
- Other websites cannot reach the Editor through your browser. To that end, the server only answers to an IP address, a name without dots, or one ending in `.local`, `.lan`, `.home`, `.internal`, `.home.arpa`, `.localdomain` or `.ts.net` (Tailscale). With any other name, use the IP.
- It only exists in the Editor. Nothing ends up in your builds.

## Troubleshooting

| Problem | Fix |
|---|---|
| It does not connect | Same network, the address shown in *Tools › Remote Player*, and a firewall that lets Unity accept connections. |
| I see the game but input does nothing | Install the Input System and set *Active Input Handling* to *Input System Package* or *Both*. |
| It asks for a PIN and I forgot it | Set another one or remove it in *Tools › Remote Player*. |
| It asks for a token | It was set in a version before the PIN. It keeps working; set a PIN or remove it in *Tools › Remote Player*. |
| "Open it by IP address…" | The name you used is not a local one. Use the IP. |
| Under 60 fps on the same Mac after updating | Restart Unity. It cannot replace the video library while it is open. |
| Fewer fps than expected | The package sets no limit, but the game may: look for `Application.targetFrameRate` and `QualitySettings.vSyncCount`. A game with no limit of its own can also fill the GPU and add delay. Look at your GPU load. Large monitors and other videos playing compete with the game. |

## Limitations

- The web client's buttons and messages are in Spanish for now.
- H.264 needs Unity on a Mac. Viewers without limits share one stream. Those with a limit of their own or a slow connection share another, at the lowest of their limits.
- Motion sensors only work with a [client of your own](docs/protocol.md): browsers do not give them to a page opened by IP.

## Documentation

| | |
|---|---|
| [Architecture](docs/architecture.md) | How it works inside, file by file, and the Unity quirks behind each decision. |
| [Protocol](docs/protocol.md) | Every message, to write your own client. |
| [Development](docs/development.md) | Set up, test, add buttons, rebuild the native library. |
| [AGENTS.md](AGENTS.md) · [llms.txt](llms.txt) | For AI agents. |

## License

[MIT](LICENSE)

Independent project, not affiliated with or endorsed by Unity Technologies. Unity is a trademark of Unity Technologies.

---

<p align="center">
  <b>Did it help? Try Pocket Dunk, by the same author. Free on iOS and Android.</b><br><br>
  <a href="https://pocketdunk.terrizzza.com/en/"><img src=".github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, on the App Store and Google Play"></a><br>
  <a href="https://apps.apple.com/app/pocket-dunk/id6794721248">App Store</a> · <a href="https://play.google.com/store/apps/details?id=com.terrizzza.pocketdunk">Google Play</a> · <a href="https://pocketdunk.terrizzza.com/en/">pocketdunk.terrizzza.com</a>
</p>

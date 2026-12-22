# Instructions for AI agents

The user wants Remote Player for Unity set up in **their** Unity project. Work in the user's Unity project (the folder with `Assets/`, `Packages/manifest.json` and `ProjectSettings/`), not in this repo. Ask for its path if you are not in it.

## 1. Add the package

In `Packages/manifest.json`, add to `"dependencies"`:

```json
"com.terrizzza.remoteplayer": "https://github.com/terrizzza/remote-player-for-unity.git?path=/Packages/com.terrizzza.remoteplayer"
```

Requires Unity 6 (`6000.0`) or newer: check `ProjectSettings/ProjectVersion.txt`.

## 2. Make input work

- If `"com.unity.inputsystem"` is not in `manifest.json`, add it with the version Unity offers for that Editor (e.g. `"1.11.2"`).
- In `ProjectSettings/ProjectSettings.asset`, `activeInputHandler` must be `1` (Input System) or `2` (Both). If it is `0`, set it to `2` so existing `Input.*` code keeps working. Tell the user Unity must restart for this to apply.
- Warn the user: code that reads the legacy Input Manager (`Input.GetKey`, `Input.touches`, `Input.acceleration`…) receives nothing from remote clients. Only Input System devices are injected. Grep `Assets/` for `Input.Get` / `Input.touch` and report what you find; do not rewrite it unless asked.

## 3. Verify

With the Editor open (it resolves packages on focus), from the same machine:

```sh
curl -s localhost:47801/control/status
```

JSON means the server is running. If the user changed the port in *Tools › Remote Player*, use port + 1.

## 4. Tell the user how to connect

Find the machine's LAN IP (macOS: `ipconfig getifaddr en0`; Windows: `ipconfig`; Linux: `hostname -I`) and give them:

```
http://<LAN-IP>:47801
```

It opens in any browser on the same network (phone, tablet, another computer). *Tools › Remote Player* shows the same URL, the port and an optional token.

## Optional: native apps (macOS only, needs Xcode)

Only if the user asks. From a clone of this repo:

```sh
cd Client
xcodebuild -project RemotePlayer.xcodeproj -scheme RemotePlayerMac -configuration Release -derivedDataPath build build
open "build/Build/Products/Release/Remote Player for Unity.app"
```

iOS needs the user's own Apple team and a unique bundle id: ask for them, then

```sh
xcodebuild -project Client/RemotePlayer.xcodeproj -scheme RemotePlayeriOS -destination 'generic/platform=iOS' \
  -allowProvisioningUpdates DEVELOPMENT_TEAM=<TEAM_ID> PRODUCT_BUNDLE_IDENTIFIER=<unique.bundle.id> build
```

## Editor control (loopback only)

`curl localhost:47801/control/<cmd>` with `status`, `refresh`, `save`, `recompile`, `play`, `stop`, `restart` (save and reopen the project) or `quit` (save and close). Useful to compile and test while the Editor is not focused.

## Do not

- Do not commit secrets or the user's token: settings live in EditorPrefs, not in the project.
- Do not copy this repo's `Client/` or `tools/` into the Unity project.

<p align="center">
  <a href="https://pocketdunk.terrizzza.com"><img src=".github/pocket-dunk-firma.png" width="600" alt="Pocket Dunk: Infinite Basketball"></a><br>
  <sub>Creado por el autor de <b>Pocket Dunk</b>, hecho con Unity · <a href="https://pocketdunk.terrizzza.com"><b>pocketdunk.terrizzza.com</b></a></sub>
</p>

<p align="center"><img src=".github/icon.png" width="112" alt="Icono de Remote Player for Unity"></p>

# Remote Player for Unity

Juega y controla el **Editor de Unity** desde otro dispositivo de tu red: navegador, Mac, iPhone o iPad. Solo envía la imagen del Game view y recibe el input (teclado, ratón, multitáctil, mando y sensores). Nada de compartir pantalla.

[English below](#english)

> [!TIP]
> **🤖 Listo para tu IA.** Abre tu proyecto de Unity con tu asistente (Claude Code, Codex, Cursor…) y dile:
>
> ```
> Mira este repo y pónmelo en mi proyecto de Unity: https://github.com/terrizzza/remote-player-for-unity
> ```
>
> El repo incluye [`AGENTS.md`](AGENTS.md) con los pasos exactos para el agente: instala el paquete, activa el Input System y te da la URL para conectarte.

## Qué incluye

| Parte | Dónde | Para qué |
|---|---|---|
| Paquete Unity | `Packages/com.terrizzza.remoteplayer` | Servidor dentro del Editor. Arranca solo al abrir Unity. |
| Cliente web | lo sirve el propio paquete | Cualquier navegador, sin instalar nada. |
| App macOS e iOS/iPadOS | `Client/` | Cliente nativo (SwiftUI) con multitáctil, mando y sensores. |

## Inicio rápido (2 minutos)

**1. Instala el paquete** (Unity 6 o superior). En Unity: *Window › Package Manager › **+** › Add package from git URL…*

```
https://github.com/terrizzza/remote-player-for-unity.git?path=/Packages/com.terrizzza.remoteplayer
```

O añade esta línea a `Packages/manifest.json`, dentro de `"dependencies"`:

```json
"com.terrizzza.remoteplayer": "https://github.com/terrizzza/remote-player-for-unity.git?path=/Packages/com.terrizzza.remoteplayer"
```

**2. Activa el Input System** (para que llegue el input): instala `com.unity.inputsystem` y pon *Project Settings › Player › Active Input Handling* en **Input System Package** o **Both**.

**3. Conéctate.** Abre *Tools › Remote Player*: verás la IP del ordenador y la URL del cliente web. Desde cualquier dispositivo de la misma red abre:

```
http://<IP-del-ordenador-con-Unity>:47801
```

Listo: imagen del juego, Play/Pause/Stop/Step, resolución del Game view, consola de Unity (acoplable arriba, abajo, a la izquierda o a la derecha, y redimensionable) y todo el input. Es la misma interfaz en Windows, macOS, Linux, iPhone, iPad y Android.

**Como app de escritorio** (ventana propia, sin barra del navegador), en Windows o macOS:

```sh
# Windows (Edge viene instalado)
msedge --app=http://<IP>:47801
# macOS
open -na "Google Chrome" --args --app=http://<IP>:47801
```

## Añadir botones a la barra

La barra se monta con módulos en `Packages/com.terrizzza.remoteplayer/Web~/index.html` (sección *Toolbar modules*). Un botón nuevo es una línea:

```js
tool("right", button("guardar", "Guardar todo", icons.editor, () => send({ t: "cmd", c: "save" })));
```

`tool(lado, elemento, update?)` lo coloca a la izquierda o a la derecha; `update({ connected, state, touchMode })` se llama en cada refresco. También hay `menu(...)` para desplegables y `window.RP` con lo mismo para scripts externos.

## En el mismo ordenador

Abre `http://localhost:47801` (o el lanzador de app) en el ordenador donde corre Unity y puedes tenerlo **minimizado**: sigue enviando imagen. A los visores locales les llega a resolución completa; los de la red siguen con el ancho máximo y la calidad adaptativa de los ajustes.

**En Mac, el navegador recibe vídeo H.264 por hardware**, hasta 120 fps y con unos 20 ms de retraso (medido en un M4 a 1320×2868). Solo funciona en `localhost`, porque los navegadores reservan el descodificador para páginas seguras; si abres la IP de este mismo Mac, el servidor te lleva a `localhost`. En Windows y Linux, y para los visores de la red, se usa JPEG, hasta 60 fps.

Mientras alguien mira y Unity está en segundo plano, el paquete (solo en Mac) frena el repintado de las ventanas de Unity, que gastaba media GPU, y en cualquier sistema limita el juego a los FPS que se envían. Todo vuelve a la normalidad al poner Unity delante o al cerrar el último visor.

## Resolución y datos

El botón del velocímetro (*Calidad de imagen*) baja la resolución (1080p a 360p, por el lado corto) y pone un tope de datos (40 a 2 Mb/s) **solo en ese navegador**, que lo recuerda. El Game view de Unity no cambia. La barra muestra los Mb/s que llegan; el sonido va aparte (unos 1,5 Mb/s).

Con JPEG, un tope bajo se paga en fps: baja primero la resolución. El vídeo H.264 aguanta mucho mejor (540p a 60 fps con 2 Mb/s). Todos los navegadores que reciben vídeo comparten el mismo, con el tope más bajo que haya pedido cualquiera de ellos.

## Ajustes

En *Tools › Remote Player*: activar/desactivar, puerto (por defecto **47800**; el web usa el siguiente, **47801**), token opcional, calidad JPEG, ancho máximo y FPS máximos (por encima de 60 solo cuentan para el vídeo del mismo Mac). Se guardan en EditorPrefs, no en el proyecto, así que no ensucian tu repo.

## Sonido

Apagado por defecto. En el cliente web, el botón del altavoz lo activa para ese visor (hay que pulsarlo en cada visita: los navegadores lo exigen). Las apps nativas todavía no lo reproducen. Si el juego se silencia al perder el foco, el paquete lo reactiva mientras alguien escucha, así que también sonará en el ordenador con Unity.

## Input

El paquete crea dispositivos virtuales del **Input System** (Keyboard, Mouse, Touchscreen, Gamepad, Accelerometer, Gyroscope, AttitudeSensor) y les mete el estado. Los ven `Keyboard.current`, las `InputAction`, `EnhancedTouch` y la UI con `InputSystemUIInputModule`.

> [!WARNING]
> El **Input Manager antiguo** (`Input.GetKey`, `Input.touches`, `Input.acceleration`…) **no se puede inyectar**. Lo que lea por esa vía no recibirá nada.

## Apps nativas (opcional)

Necesitas Xcode 15+ en un Mac.

**macOS** (firma ad-hoc, sin cuenta de Apple):

```sh
cd Client
xcodebuild -project RemotePlayer.xcodeproj -scheme RemotePlayerMac -configuration Release -derivedDataPath build build
open "build/Build/Products/Release/Remote Player for Unity.app"
```

Si macOS la bloquea la primera vez: clic derecho › Abrir. Acepta el permiso de *Red local*. Escribe la IP del ordenador con Unity y pulsa **Conectar**. **Ratón = táctil** (activado por defecto) convierte el clic en toques y el pellizco del trackpad en dos dedos, pensado para juegos móviles.

**iPhone / iPad**: abre `Client/RemotePlayer.xcodeproj`, target **RemotePlayeriOS**, y en *Signing & Capabilities* elige tu equipo y cambia el *Bundle Identifier* por uno tuyo (p. ej. `com.tunombre.remoteplayer`). Conecta el dispositivo y pulsa ▶︎. La primera vez: *Ajustes › General › VPN y gestión de dispositivos* › confía en el desarrollador, y activa el *Modo desarrollador* si lo pide. Por terminal:

```sh
xcodebuild -project Client/RemotePlayer.xcodeproj -scheme RemotePlayeriOS -destination 'generic/platform=iOS' \
  -allowProvisioningUpdates DEVELOPMENT_TEAM=<TU_TEAM_ID> PRODUCT_BUNDLE_IDENTIFIER=com.tunombre.remoteplayer build
```

Envía multitáctil nativo (hasta 10 dedos), acelerómetro, giroscopio y actitud.

## Con el ordenador bloqueado

Unity solo refresca assets al recuperar el foco. Sin foco, el paquete hace `AssetDatabase.Refresh` cada pocos segundos (fuera de Play), así que los cambios en scripts se compilan aunque el Mac esté bloqueado, y evita que App Nap frene al Editor. Los clientes muestran el progreso de compilación y el primer error. El menú *Editor* (web) y el martillo (apps) permiten refrescar, guardar, recompilar y reiniciar Unity.

**Para agentes de IA**, solo desde el propio ordenador (loopback):

```sh
curl localhost:47801/control/status    # estado en JSON
curl localhost:47801/control/refresh   # también: save, recompile, play, stop, restart, quit
```

## Seguridad

- Solo acepta conexiones desde IPs privadas (192.168/16, 10/8, 172.16/12, 100.64/10 —Tailscale/WireGuard— y loopback).
- Está pensado para la red local. Para usarlo desde fuera, monta un túnel WireGuard (o Tailscale) hasta tu red y abre la misma dirección; no abras los puertos en el router.
- Token opcional: si lo pones, todos los clientes deben enviarlo.
- Varios visores a la vez: todos ven el juego y todos pueden controlarlo.
- `/control/*` solo responde a peticiones desde el propio ordenador.
- Es una herramienta de desarrollo, solo para el Editor: no se incluye en tus builds.

## Cómo funciona

TCP con mensajes `[u32 longitud][u8 tipo][datos]`: tipo 1 es JSON (comandos, input, estado), tipo 2 es un frame JPEG, tipo 3 es sonido PCM de 16 bits, solo si el visor lo pide, y tipo 4 es vídeo H.264 (`[2][clave][0 ×6][f64 LE instante en ms][Annex B]`), solo si el visor manda `{"t":"video","d":true}`; se confirma con `{"t":"ack","b":4}`. `{"t":"quality","side":720,"kbps":10000}` limita la imagen de ese visor (0 = sin límite). El navegador usa lo mismo sobre WebSocket. El servidor lee el Game view con `AsyncGPUReadback`, codifica el JPEG en otro hilo y deja como mucho 3 frames sin confirmar (4 en el mismo ordenador), bajando la calidad si la red no da para más (como mucho una vez por segundo, para que la imagen no parpadee). Al entrar o salir de Play, Unity recarga el dominio y el cliente se reconecta solo.

El vídeo lo comprime `Editor/RemotePlayerVideo.dylib`, cuyo código está en `Native~`. Para recompilarla: `Native~/build.sh "<ruta de Unity.app>"` y reiniciar el Editor.

Prueba sin clientes: `python3 tools/protocol_test.py <ip> [puerto] [token]`.

## Problemas frecuentes

| Síntoma | Solución |
|---|---|
| No conecta | Misma red, IP de *Tools › Remote Player*, el cortafuegos (macOS o Windows) debe permitir a Unity conexiones entrantes. |
| Se ve, pero el input no hace nada | Input System instalado y *Active Input Handling* en *Input System* o *Both*. |
| Pide token | Pon el mismo que en *Tools › Remote Player* o déjalo vacío en ambos. |
| Va a menos de 60 fps en el mismo Mac tras actualizar el paquete | Reinicia Unity: no puede cambiar la biblioteca de vídeo mientras está abierto. |
| Imagen negra | Debe existir un Game view (si no hay, el paquete lo abre). |

## Limitaciones

- El vídeo H.264 es solo para navegadores en el mismo Mac. La red y las apps nativas usan JPEG.
- Los ejes de los sensores van tal cual los da CoreMotion.
- El teclado físico en iOS no se envía.

---

## English

Play and control the **Unity Editor** from another device on your network: browser, Mac, iPhone or iPad. It streams only the Game view and sends input back (keyboard, mouse, multitouch, gamepad, motion sensors). No screen sharing.

> [!TIP]
> **🤖 AI-ready.** Open your Unity project with your coding agent and say:
>
> ```
> Look at this repo and set it up in my Unity project: https://github.com/terrizzza/remote-player-for-unity
> ```
>
> [`AGENTS.md`](AGENTS.md) has the exact steps for the agent.

**Quick start**

1. Unity 6+ → *Package Manager › + › Add package from git URL…* → `https://github.com/terrizzza/remote-player-for-unity.git?path=/Packages/com.terrizzza.remoteplayer`
2. Install `com.unity.inputsystem` and set *Active Input Handling* to *Input System Package* or *Both*. The legacy Input Manager cannot be injected.
3. Open `http://<editor-machine-ip>:47801` in any browser on the same network. *Tools › Remote Player* shows the IP and settings (port 47800, optional token, quality, max width, FPS).

**On the same Mac**, open `http://localhost:47801`: the browser gets hardware H.264, up to 120 fps with about 20 ms of delay (measured on an M4). The network, the native apps, Windows and Linux use JPEG, up to 60 fps. While someone watches and Unity is in the background, its own windows repaint less and the game is held at the streamed frame rate; both return when Unity comes to the front.

**Resolution and data**: the gauge button lowers the resolution (1080p to 360p, short side) and caps the picture's data (40 to 2 Mb/s) for that browser only. With JPEG a low cap costs frames, so lower the resolution first; H.264 copes much better. Browsers that get video share one stream, at the lowest cap any of them asked for.

**Native apps** (optional, `Client/`): build the `RemotePlayerMac` scheme (ad-hoc signed, see the commands above). For iOS pick your own team and bundle identifier in Xcode, or pass `DEVELOPMENT_TEAM=` and `PRODUCT_BUNDLE_IDENTIFIER=` to `xcodebuild`.

**Security**: made for the local network. To use it from outside, set up a WireGuard (or Tailscale) tunnel to your network and open the same address; do not forward the ports on your router. Private IPs only, optional token, `/control/*` endpoints answer loopback only, Editor-only code (never in player builds).

**Protocol**: `[u32 length][u8 type][payload]` over TCP (WebSocket for the browser); type 1 = JSON, type 2 = JPEG frame, type 3 = 16-bit PCM sound (off until the viewer asks; web client only for now), type 4 = H.264 video (`[2][key][0 ×6][f64 LE capture ms][Annex B]`, browsers on the same Mac that send `{"t":"video","d":true}`; acknowledged with `{"t":"ack","b":4}`). `{"t":"quality","side":720,"kbps":10000}` limits that viewer's picture (0 = no limit). Test with `python3 tools/protocol_test.py <ip>`.

## Licencia / License

[MIT](LICENSE)

---

<p align="center">
  <a href="https://pocketdunk.terrizzza.com"><img src=".github/pocket-dunk-firma.png" width="600" alt="Pocket Dunk: Infinite Basketball"></a><br>
  <b>¿Te ha servido? Prueba Pocket Dunk, gratis en iOS y Android → <a href="https://pocketdunk.terrizzza.com">pocketdunk.terrizzza.com</a></b><br>
  <sub>Found it useful? Try Pocket Dunk, free on iOS and Android → <a href="https://pocketdunk.terrizzza.com">pocketdunk.terrizzza.com</a></sub>
</p>

# Unity Remote Player

Player remoto nativo para el Editor de Unity en tu red local (o por WireGuard). Solo envía la imagen del Game view y recibe el input: nada de compartir pantalla.

- **Paquete Unity** (`Packages/com.terrizzza.remoteplayer`): servidor dentro del Editor. Arranca solo al abrir Unity.
- **App macOS e iOS/iPadOS** (`Client/`): ve el juego, lo controla con Play/Pause/Stop/Step y le manda teclado, ratón, toques, mando y sensores.

[English below](#english)

## Instalar el paquete en Unity (Unity 6+)

Package Manager → **+** → *Add package from git URL…*:

```
https://github.com/<usuario>/<repo>.git?path=/Packages/com.terrizzza.remoteplayer
```

O *Add package from disk…* y eliges `Packages/com.terrizzza.remoteplayer/package.json`.

Ajustes en **Tools › Remote Player**: activar/desactivar, puerto (por defecto **47800**), token opcional, calidad JPEG, ancho máximo y FPS máximos. Se guardan en EditorPrefs (no tocan el proyecto). La ventana muestra la IP del Mac y si hay un visor conectado.

Para el input el juego debe usar el **Input System** (`com.unity.inputsystem`), con *Active Input Handling* en *Input System* o *Both*. El paquete crea dispositivos virtuales (Keyboard, Mouse, Touchscreen, Gamepad, Accelerometer, Gyroscope, AttitudeSensor) y les mete el estado. Los ven `Keyboard.current`, las `InputAction`, `EnhancedTouch` y la UI con `InputSystemUIInputModule`.

> ⚠️ El **Input Manager antiguo** (`Input.GetKey`, `Input.touches`, `Input.acceleration`…) **no se puede inyectar**. Lo que lea por esa vía no recibirá nada del cliente.

## Cliente web (sin instalar nada)

El paquete también sirve una página en el puerto siguiente al del servidor: **http://<IP>:47801** (la IP de tu Mac con Unity; *Tools › Remote Player* la muestra). Funciona en Safari, Chrome, el navegador de Orca y Safari del iPhone/iPad: imagen del juego, Play/Pause/Stop, resolución del Game view, consola, avisos de carga, teclado, ratón, multitáctil, rueda y mando (Gamepad API). Igual que el TCP, solo acepta IPs privadas y pide el token si lo has puesto.

## Con el Mac bloqueado

Unity solo refresca assets al recuperar el foco. Sin foco, el paquete hace `AssetDatabase.Refresh` cada pocos segundos (fuera de Play), así que los cambios en scripts se compilan solos aunque el Mac esté bloqueado, y evita que App Nap frene al Editor. Los clientes muestran «Compilando scripts…» con su progreso por assembly y «Errores de compilación» con el primero; si pulsas Play mientras compila, entra en Play al terminar. El menú *Editor* (web) y el martillo (apps) permiten refrescar, guardar todo, recompilar y reiniciar Unity.

Para agentes, solo desde el propio Mac: `curl localhost:47801/control/status` (estado en JSON) y `/control/refresh`, `save`, `recompile`, `play`, `stop`, `restart` (guarda y reabre el proyecto) o `quit` (guarda y cierra).

## App macOS

```
cd Client
xcodebuild -project UnityRemotePlayer.xcodeproj -scheme RemotePlayerMac -configuration Release -derivedDataPath build build
open "build/Build/Products/Release/Unity Remote Player.app"
```

Va firmada ad-hoc. Si macOS la bloquea al abrirla la primera vez: clic derecho › Abrir, o `xattr -dr com.apple.quarantine "Unity Remote Player.app"`. La primera conexión a la LAN puede pedir permiso de *Red local*: acéptalo.

Uso: escribe la IP del Mac con Unity (recuerda la última; por defecto `<IP>`) y pulsa **Conectar**. En la barra tienes Play/Stop, Pause, Step, la resolución del Game view (la misma lista que su desplegable), la consola de Unity, el estado del editor y la lectura fps · RTT. Con la ventana enfocada se envían teclado y ratón. **Ratón = táctil** (activado por defecto) convierte el clic izquierdo en un toque y el pellizco del trackpad en dos toques, pensado para juegos móviles. Desactívalo para mandar ratón normal. Un mando conectado al Mac llega como Gamepad.

## App iPhone / iPad

1. Abre `Client/UnityRemotePlayer.xcodeproj` en Xcode y elige el target **RemotePlayeriOS**.
2. Conecta el iPhone y selecciónalo como destino. La firma es automática con el equipo `<TU_TEAM_ID>`.
3. Pulsa ▶︎. La primera vez, en el iPhone: Ajustes › General › VPN y gestión de dispositivos › confía en el desarrollador. Activa también el *Modo desarrollador* si te lo pide.
4. Acepta el permiso de *Red local* al conectar.

Envía multitáctil nativo (hasta 10 dedos) y acelerómetro, giroscopio y actitud (solo en Play). El overlay de arriba tiene los controles y se puede plegar.

## Cómo funciona

TCP con mensajes `[u32 longitud][u8 tipo][datos]`: tipo 1 es JSON (comandos, input, estado) y tipo 2 es un frame JPEG. El servidor lee la textura del Game view con `AsyncGPUReadback`, codifica el JPEG en otro hilo y deja como mucho 2 frames sin confirmar, bajando la calidad si la red no da para más. Sigue funcionando sin foco y con el Mac bloqueado (`runInBackground` + despertar el bucle del editor). Solo acepta conexiones desde IPs privadas (192.168/16, 10/8, 172.16/12, 100.64/10, loopback). Si pones un token, el cliente debe enviarlo.

Al entrar o salir de Play, Unity recarga el dominio y la conexión se corta un momento: el cliente se reconecta solo.

Prueba sin app: `python3 tools/protocol_test.py <ip>` comprueba stream, Play/Pause/Stop y envío de input.

## Limitaciones

- Vídeo en JPEG (no H.264). En LAN da unos 60 fps en Play; en Edit mode, unos 18.
- Necesita que exista un Game view (si no hay ninguno, lo abre).
- Los ejes de los sensores van tal cual los da CoreMotion, sin adaptarlos al formato de Unity en iOS.
- Teclado físico en iOS: no se envía.

---

## English

Native remote player for the Unity Editor over your LAN/VPN. It streams the Game view only and sends input back.

- **Unity package**: Package Manager → *Add package from git URL* → `https://github.com/<user>/<repo>.git?path=/Packages/com.terrizzza.remoteplayer`. Settings live in **Tools › Remote Player** (default port 47800, optional token).
- **Web client**: open `http://<editor-mac-ip>:47801` in any browser (same features, nothing to install).
- **macOS app**: build the `RemotePlayerMac` scheme from `Client/UnityRemotePlayer.xcodeproj` (ad-hoc signed). Enter the Editor Mac's IP and connect.
- **iOS app**: run the `RemotePlayeriOS` scheme on a device (automatic signing).

Input is injected into virtual Input System devices (keyboard, mouse, touchscreen, gamepad, motion sensors). The legacy Input Manager cannot be injected. Video is JPEG over TCP, ~60 fps in Play mode on a LAN.

License: MIT.

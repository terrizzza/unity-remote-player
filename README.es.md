<p align="center">
  <a href="https://pocketdunk.terrizzza.com/es/"><img src=".github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, en App Store y Google Play"></a>
</p>

<p align="center"><img src=".github/icon.png" width="112" alt="Icono de Remote Player for Unity"></p>

<h1 align="center">Remote Player for Unity</h1>

<p align="center">
  Juega y controla el <b>Editor de Unity</b> desde cualquier navegador, Mac, iPhone o iPad de tu red,<br>
  o incrústalo en tu IDE de agentes (ADE).<br>
  <a href="README.md">English</a> · <b>Español</b>
</p>

Solo envía la imagen del Game view y recibe lo que haces: teclado, ratón, multitáctil, mando y sensores de movimiento. No comparte la pantalla y no hace falta tocar la ventana de Unity.

<p align="center"><img src="docs/images/web-client.png" width="100%" alt="El cliente web: Pocket Dunk en marcha en el Editor, con la consola de Unity acoplada a la derecha"></p>

> [!TIP]
> **🤖 Que lo instale tu IA.** Abre tu proyecto de Unity con tu asistente (Claude Code, Codex, Cursor…) y dile:
>
> ```
> Mira este repo y pónmelo en mi proyecto de Unity: https://github.com/terrizzza/remote-player-for-unity
> ```
>
> En [`AGENTS.md`](AGENTS.md) tiene los pasos exactos.

## Inicio rápido

**1. Instala el paquete** (Unity 6 o superior): *Window › Package Manager › **+** › Install package from git URL…*

```
https://github.com/terrizzza/remote-player-for-unity.git?path=/Packages/com.terrizzza.remoteplayer
```

**2. Activa el Input System.** Instala `com.unity.inputsystem` y pon *Project Settings › Player › Active Input Handling* en **Input System Package** o **Both**.

**3. Ábrelo en un navegador:**

| Dónde | Dirección |
|---|---|
| El ordenador con Unity | `http://localhost:47801` |
| Cualquier otro dispositivo de la red | `http://<IP de ese ordenador>:47801` |

La dirección exacta sale en *Tools › Remote Player*. El servidor arranca solo cada vez que abres Unity.

## Dónde funciona

| | Pensado para | Probado en |
|---|---|---|
| **Editor de Unity** (el servidor) | Unity 6 en macOS, Windows o Linux | macOS con Apple silicon. **En Windows y Linux el código está preparado, pero aún no se ha ejecutado**. |
| **Visor** | Cualquier dispositivo con un navegador moderno: Windows, macOS, Linux, Android, iPhone, iPad… | Chrome y Edge en Windows 11; Chrome, Firefox y WebKit (el motor de Safari, a tamaño de iPhone y iPad) en macOS |

El paquete es C# y el cliente web es una sola página: no hay que instalar nada en el dispositivo que mira. El resto del código de este repo son las [apps opcionales](#apps-nativas-opcional).

## Qué tienes en el navegador

| Botón | Qué hace |
|---|---|
| Play, Pause, Step | Lo mismo que en Unity. Si está compilando, Play espera y arranca al terminar. |
| Ajustar a esta ventana | El juego toma el tamaño de tu ventana y la sigue. Para todos: manda el último que lo pulse. Otra pulsación vuelve a lo anterior. |
| Resolución del Game view | La lista de Unity. La cambia en el Editor, para todos. |
| Calidad de imagen | Resolución (1080p a 360p) y límite de datos (40 a 2 Mb/s), **solo en ese navegador**. |
| Ratón = táctil | Activado por defecto: el clic llega al juego como toque. Desactívalo para enviar un ratón. |
| Sonido | Apagado por defecto, y en cada visita, porque los navegadores exigen un clic. |
| Acciones del Editor | Refrescar assets, guardar todo, recompilar, reiniciar Unity. |
| Consola | La de Unity: búsqueda, filtros y agrupado. Respeta su ajuste *Clear on Play*. Ponla a la izquierda, derecha, arriba o abajo, y arrastra para cambiar su tamaño. |

Pueden mirar varias personas a la vez. Todas pueden controlar el juego.

### Incrústalo en tu IDE de agentes

El player es una página web normal, así que cabe donde quepa una web: el panel de navegador de un ADE (IDE de agentes) como Orca o Cursor, un panel de control o un `<iframe>`. Abre ahí `http://localhost:47801` y juega al lado de tu agente, que puede compilar y dar a Play [por HTTP](#para-scripts-y-agentes-de-ia).

```html
<iframe src="http://localhost:47801" allow="autoplay; fullscreen; gamepad"></iframe>
```

### En ventana propia

Para tenerlo en ventana propia, sin barras del navegador:

```sh
msedge --app=http://<IP>:47801                                # Windows
open -na "Google Chrome" --args --app=http://<IP>:47801       # macOS
```

## Velocidad

| Visor | Imagen | Hasta |
|---|---|---|
| Navegador en el mismo Mac, en `localhost` | H.264 por hardware, resolución completa | Sin límite. Medido: 120 fps, unos 20 ms de retraso |
| [App de Windows y Linux](#windows-y-linux), por red | H.264 por hardware, resolución completa | Sin límite. Medido en Windows 11: 120 fps y 14 Mb/s a 640×1124 |
| Todo lo demás: navegadores de la red, las otras apps, Unity en Windows o Linux | JPEG | Sin límite: lo que aguanten la red, la CPU y el visor |

Medido en un M4 con un juego a 1320×2868. Los navegadores solo dejan descodificar vídeo por hardware a las páginas seguras: `localhost` lo es y una dirección de la red no. La app de Windows y Linux no tiene esa restricción. Si abres la IP de este mismo Mac, el servidor te lleva a `localhost`.

**¿Va a tirones por Wi-Fi?** Baja primero la resolución, a 720p o 540p. El límite de datos es para conexiones flojas: con JPEG se paga en fps. Sin límite, el servidor ya baja solo la calidad JPEG cuando la red no da para más.

**Unity puede estar tapado o minimizado.** Mientras alguien mira y Unity está en segundo plano, en Mac el paquete frena el repintado de las ventanas de Unity, que vuelve a la normalidad al poner Unity delante. Los fps del juego no se tocan nunca. Dar a Play o quitar la pausa tampoco pone ya Unity en primer plano ni lo des-minimiza, en Mac, Windows y Linux.

## Input

El paquete crea dispositivos virtuales del **Input System**: teclado, ratón, pantalla táctil, mando, acelerómetro, giroscopio y sensor de actitud. Los ven `Keyboard.current`, `InputAction`, `EnhancedTouch`, uGUI con `InputSystemUIInputModule` y UI Toolkit.

> [!WARNING]
> El **Input Manager antiguo** (`Input.GetKey`, `Input.touches`, `Input.acceleration`…) no se puede inyectar. El código que lo lea no recibe nada.

## Ajustes

*Tools › Remote Player*. Se guardan en tu ordenador y no en el proyecto, así que no ensucian tu repo.

| Ajuste | Por defecto | |
|---|---|---|
| Server enabled | Sí | |
| Port | 47800 | Apps Swift. El navegador, Electron y Android usan el siguiente, 47801. |
| Token | Vacío | Si lo pones, todos los visores deben escribirlo. |
| JPEG quality | 70 | El máximo al que puede llegar por red. |
| Max width | 1280 | Para los visores de la red que reciben JPEG. |

## Apps nativas (opcional)

En [`Client/`](Client). Ninguna es necesaria: con el navegador basta.

### Apple

Clientes SwiftUI para macOS 14 e iOS/iPadOS 17 o superior. Añaden multitáctil nativo (hasta 10 dedos) y sensores de movimiento. Todavía no tienen sonido ni H.264. Necesitas Xcode.

**macOS**, sin cuenta de Apple:

```sh
cd Client
xcodebuild -project RemotePlayer.xcodeproj -scheme RemotePlayerMac -configuration Release -derivedDataPath build build
open "build/Build/Products/Release/Remote Player for Unity.app"
```

**iPhone e iPad**: abre `Client/RemotePlayer.xcodeproj`, elige el target **RemotePlayeriOS** y, en *Signing & Capabilities*, tu equipo y un *Bundle Identifier* tuyo. Después ejecútalo en el dispositivo. La primera vez, confía en el desarrollador en *Ajustes › General › VPN y gestión de dispositivos* y activa el *Modo desarrollador* si lo pide. Por terminal:

```sh
xcodebuild -project Client/RemotePlayer.xcodeproj -scheme RemotePlayeriOS -destination 'generic/platform=iOS' \
  -allowProvisioningUpdates DEVELOPMENT_TEAM=<TEAM_ID> PRODUCT_BUNDLE_IDENTIFIER=com.tunombre.remoteplayer build
```

### Windows y Linux

El cliente web en una ventana de Electron. Recibe H.264 por la red, recuerda la dirección, arranca con sonido y deja al juego los atajos del navegador. F10 cambia de ordenador y F11 es pantalla completa. Necesitas Node.js.

```sh
cd Client/Desktop
npm install
npm start          # probarla
npm run dist       # .exe portable y .AppImage para x64, en dist/
```

### Android

El cliente web en una app a pantalla completa, para Android 11 o superior. Añade los sensores de movimiento y arranca con sonido. Atrás cambia de ordenador. Necesitas JDK 17 o superior y el SDK de Android, con `ANDROID_HOME` apuntando a él.

```sh
cd Client/Android
./gradlew assembleDebug
adb install app/build/outputs/apk/debug/app-debug.apk
```

> [!NOTE]
> La app de Windows se ha probado en Windows 11, por red. Las de Linux y Android compilan, pero aún no se han ejecutado en esos sistemas.

## Para scripts y agentes de IA

Desde el ordenador con Unity, aunque su ventana esté detrás o el Mac bloqueado:

```sh
curl localhost:47801/control/status    # {"state":"editing","compiling":false,…}
curl localhost:47801/control/play      # también: stop, refresh, save, recompile, restart, quit
```

## Seguridad

Es una herramienta de desarrollo **para tu red local**:

- Solo entran direcciones privadas: red local, link-local, loopback y 100.64.0.0/10, que es la de Tailscale.
- Para usarlo desde fuera, monta un túnel WireGuard (o Tailscale) hasta tu red y abre la misma dirección. **No abras los puertos en el router.**
- El tráfico no va cifrado y el token es opcional. En una red que compartas con desconocidos, ponlo.
- `/control/*` solo responde al ordenador con Unity, y otras webs no pueden usar tu navegador para llegar al Editor.
- Solo existe en el Editor. En tus builds no entra nada.

## Problemas frecuentes

| Problema | Solución |
|---|---|
| No conecta | Misma red, la dirección que sale en *Tools › Remote Player* y un cortafuegos que deje a Unity aceptar conexiones. |
| Veo el juego, pero no responde | Instala el Input System y pon *Active Input Handling* en *Input System Package* o *Both*. |
| Pide un token | Escribe el de *Tools › Remote Player* o bórralo ahí. |
| Menos de 60 fps en el mismo Mac tras actualizar | Reinicia Unity: no puede cambiar la biblioteca de vídeo mientras está abierto. |
| Menos fps de los esperados | El paquete no pone límite, pero el juego puede tenerlo: busca `Application.targetFrameRate` y `QualitySettings.vSyncCount`. Un juego sin límite propio también puede llenar la GPU y añadir retraso. Mira la carga de la GPU. Los monitores grandes y otros vídeos compiten con el juego. |

## Limitaciones

- El H.264 necesita Unity en un Mac y es solo para navegadores en ese mismo Mac y para la app de Windows y Linux. Todos comparten el mismo vídeo, con los límites más bajos que haya elegido cualquiera.
- Los ejes de los sensores llegan como los da CoreMotion, sin adaptar a los de Unity.
- La app de iOS no envía el teclado físico.

## Documentación

En inglés, para que sirva a cualquiera:

| | |
|---|---|
| [Arquitectura](docs/architecture.md) | Cómo funciona por dentro, archivo a archivo, y qué rarezas de Unity explican cada decisión. |
| [Protocolo](docs/protocol.md) | Todos los mensajes, para hacer tu propio cliente. |
| [Desarrollo](docs/development.md) | Preparar, probar, añadir botones y recompilar la biblioteca nativa. |
| [AGENTS.md](AGENTS.md) · [llms.txt](llms.txt) | Para agentes de IA. |

## Licencia

[MIT](LICENSE)

---

<p align="center">
  <b>¿Te ha servido? Prueba Pocket Dunk, del mismo autor. Gratis en iOS y Android.</b><br><br>
  <a href="https://pocketdunk.terrizzza.com/es/"><img src=".github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, en App Store y Google Play"></a><br>
  <a href="https://apps.apple.com/app/pocket-dunk/id6794721248">App Store</a> · <a href="https://play.google.com/store/apps/details?id=com.terrizzza.pocketdunk">Google Play</a> · <a href="https://pocketdunk.terrizzza.com/es/">pocketdunk.terrizzza.com</a>
</p>

<p align="center">
  <a href="https://pocketdunk.terrizzza.com/es/"><img src=".github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, en App Store y Google Play"></a>
</p>

<p align="center"><img src=".github/icon.png" width="112" alt="Icono de Unity Remote Player"></p>

<h1 align="center">Unity Remote Player</h1>

<p align="center">
  <b>Utiliza la pestaña Game de Unity desde el navegador</b>, en cualquier dispositivo de tu red<br>
  o dentro de tu IDE de agentes (ADE). Gratis y de código abierto.
</p>

<p align="center">
  <a href="https://unityremoteplayer.terrizzza.com/es/"><b>Web</b></a> · <a href="#inicio-rápido">Inicio rápido</a> · <a href="#incrústalo-en-tu-ide-de-agentes">En tu ADE</a> · <a href="#seguridad">Seguridad</a><br>
  <a href="README.md">English</a> · <b>Español</b>
</p>

<p align="center"><a href="https://unityremoteplayer.terrizzza.com/es/"><img src="docs/images/hero-es.webp" width="100%" alt="Utiliza la pestaña Game de Unity desde el navegador: un juego de ejemplo en marcha en el visor, con Play, Pause y Step en la barra"></a></p>

Solo envía la imagen del Game view y recibe lo que haces: teclado, ratón, multitáctil y mando. No comparte la pantalla y no hace falta tocar la ventana de Unity.

> [!TIP]
> **🤖 Que lo instale tu IA.** Abre tu proyecto de Unity con tu asistente (Claude Code, Codex, Cursor…) y dile:
>
> ```
> Mira este repo y pónmelo en mi proyecto de Unity: https://github.com/terrizzza/unity-remote-player
> ```
>
> En [`AGENTS.md`](AGENTS.md) tiene los pasos exactos.

## Inicio rápido

**1. Instala el paquete** (Unity 6 o superior): *Window › Package Manager › **+** › Install package from git URL…*

```
https://github.com/terrizzza/unity-remote-player.git?path=/Packages/com.terrizzza.remoteplayer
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

El paquete es C# y el cliente web es una sola página: no hay que instalar nada en el dispositivo que mira.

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

<p align="center"><img src="docs/images/ade-es.webp" width="100%" alt="Ilustración de un IDE de agentes con el juego en su panel de navegador, junto al chat del agente"></p>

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
| Chrome, Edge y Safari en la red | H.264 por hardware, resolución completa | Sin límite. Medido a 1080×2340: 118 fps. Chrome y Edge añaden unos 45 ms de retraso |
| Todo lo demás: Firefox en la red, Unity en Windows o Linux | JPEG | Sin límite: lo que aguanten la red, la CPU y el visor |

Medido en un M4 con un juego a 1320×2868. Si abres la IP de este mismo Mac, el servidor te lleva a `localhost`.

**¿Va a tirones por Wi-Fi?** Baja primero la resolución, a 720p o 540p. Sin límite de datos, el servidor ya baja solo la calidad cuando la red no da para más. Con JPEG, el límite de datos se paga en fps.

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
| Port | 47800 | TCP directo, para [clientes propios](docs/protocol.md). El navegador usa el siguiente, 47801. |
| PIN | Ninguno | 4 dígitos, opcional. *Set PIN*, *Change PIN* y *Remove* están en la misma ventana. Mira [Seguridad](#seguridad). |
| JPEG quality | 70 | El máximo al que puede llegar por red. |
| Max width | 1280 | Para los visores de la red que reciben JPEG. |

## Para scripts y agentes de IA

Desde el ordenador con Unity, aunque su ventana esté detrás o el Mac bloqueado:

```sh
curl localhost:47801/control/status    # {"state":"editing","compiling":false,…}
curl localhost:47801/control/play      # también: stop, refresh, save, recompile, restart, quit
```

Si pones un PIN, añádelo a cada llamada: `curl -H 'X-Pin: 1234' localhost:47801/control/status`.

## Seguridad

Es una herramienta de desarrollo **para tu red local**.

> [!IMPORTANT]
> **De serie no tiene PIN.** Cualquiera de la misma red que abra la dirección puede ver el juego y la consola de Unity, jugar y usar las órdenes del Editor: Play, guardar, recompilar, reiniciar y cerrar Unity. En una red que compartas con otros, pon un PIN.

**Para poner un PIN,** abre *Tools › Remote Player* en Unity, escribe 4 dígitos y pulsa *Set PIN*. Ahí están también *Change PIN* y *Remove*. En los tres casos, quien esté conectado se cae y tiene que volver a entrar.

- Con PIN, el servidor no envía imagen, sonido ni consola, ni obedece nada, hasta recibirlo: en el navegador, en clientes propios y en `/control/*`. La página que lo pide sí se carga.
- Tras 5 fallos seguidos, esa dirección espera un minuto, y el doble con cada fallo más, hasta una hora. Con 20 fallos en una hora, entre todas las direcciones, ya no entra ninguna que no hubiera entrado antes. El ordenador con Unity se libra de este segundo límite. Volver a poner el PIN lo reinicia todo.
- El PIN se guarda en tu ordenador, en las preferencias de Unity y sin cifrar, nunca en el proyecto. El navegador lo recuerda.
- Solo entran direcciones privadas: red local, link-local, loopback y 100.64.0.0/10, que es la de Tailscale.
- Para usarlo desde fuera, monta un túnel WireGuard (o Tailscale) hasta tu red y abre la misma dirección. **No abras los puertos en el router.**
- El tráfico no va cifrado, y eso incluye el PIN: frena a quien abra la dirección, no a quien espíe tu red.
- `/control/*` solo responde al ordenador con Unity.
- Otras webs no pueden llegar al Editor a través de tu navegador. Para eso, el servidor solo responde a una IP, a un nombre sin puntos o a uno acabado en `.local`, `.lan`, `.home`, `.internal`, `.home.arpa`, `.localdomain` o `.ts.net` (Tailscale). Con cualquier otro nombre, usa la IP.
- Solo existe en el Editor. En tus builds no entra nada.

## Problemas frecuentes

| Problema | Solución |
|---|---|
| No conecta | Misma red, la dirección que sale en *Tools › Remote Player* y un cortafuegos que deje a Unity aceptar conexiones. |
| Veo el juego, pero no responde | Instala el Input System y pon *Active Input Handling* en *Input System Package* o *Both*. |
| Pide un PIN y no lo recuerdo | Pon otro o quítalo en *Tools › Remote Player*. |
| Pide un token | Se puso en una versión anterior al PIN. Sigue valiendo; pon un PIN o quítalo en *Tools › Remote Player*. |
| «Open it by IP address…» | El nombre que has usado no es local. Usa la IP. |
| Menos de 60 fps en el mismo Mac tras actualizar | Reinicia Unity: no puede cambiar la biblioteca de vídeo mientras está abierto. |
| Menos fps de los esperados | El paquete no pone límite, pero el juego puede tenerlo: busca `Application.targetFrameRate` y `QualitySettings.vSyncCount`. Un juego sin límite propio también puede llenar la GPU y añadir retraso. Mira la carga de la GPU. Los monitores grandes y otros vídeos compiten con el juego. |

## Limitaciones

- Los botones y mensajes del cliente web están en español por ahora.
- El H.264 necesita Unity en un Mac. Los visores sin límites comparten un vídeo. Los que tienen un límite propio o una conexión lenta comparten otro, con el más bajo de sus límites.
- Los sensores de movimiento solo funcionan con un [cliente propio](docs/protocol.md): el navegador no los da a una página abierta por IP.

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

Proyecto independiente, sin relación con Unity Technologies ni respaldo suyo. Unity es una marca de Unity Technologies.

---

<p align="center">
  <b>¿Te ha servido? Prueba Pocket Dunk, del mismo autor. Gratis en iOS y Android.</b><br><br>
  <a href="https://pocketdunk.terrizzza.com/es/"><img src=".github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, en App Store y Google Play"></a><br>
  <a href="https://apps.apple.com/app/pocket-dunk/id6794721248">App Store</a> · <a href="https://play.google.com/store/apps/details?id=com.terrizzza.pocketdunk">Google Play</a> · <a href="https://pocketdunk.terrizzza.com/es/">pocketdunk.terrizzza.com</a>
</p>

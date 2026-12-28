# Orbe

**Español** · [English](#english)

Tu teléfono Android como ratón, teclado y mando a distancia de tu PC con Windows, por Wi-Fi. Gratis, sin anuncios, sin cuentas y sin servidores: todo queda dentro de tu casa.

Las dos apps están en español y en inglés.

<img src="fastlane/metadata/android/es-ES/images/phoneScreenshots/1.png" width="220" alt="Navegación"> <img src="fastlane/metadata/android/es-ES/images/phoneScreenshots/2.png" width="220" alt="Multimedia"> <img src="fastlane/metadata/android/es-ES/images/phoneScreenshots/3.png" width="220" alt="Teclado">

## Instalar

**En el PC (Windows 10 u 11 de 64 bits)**

1. Descarga `Orbe-Windows-….exe` desde **Releases** y ábrelo. Si Windows avisa de que no conoce la app: **Más información → Ejecutar de todas formas**.
2. Pulsa **Instalar** y acepta el aviso de administrador. Solo hace falta una vez, y después puedes borrar el archivo descargado.
3. Aparece un código QR. Déjalo a la vista.

Queda en el menú Inicio y se quita desde **Configuración › Aplicaciones**, como cualquier programa. Si prefieres no instalar nada, elige **Usar sin instalar**: funciona igual desde la carpeta donde lo guardes, menos lo de [escribir la contraseña desde el teléfono](#escribir-la-contraseña-de-windows-desde-el-teléfono).

**En el teléfono (Android 7 o más nuevo)**

1. Abre esta misma página en el navegador del teléfono y descarga `Orbe-Android-….apk` desde **Releases**.
2. Ábrelo. Android pedirá permitir la instalación desde el navegador: acéptalo e instala.
3. Abre **Orbe**, toca **Conectar un PC** y apunta al código.

Desde entonces, basta con tocar el icono de Orbe: se conecta solo. El teléfono y el PC deben usar el mismo router; el PC puede ir por cable y tu red puede seguir en "Pública".

## Gestos

| Gesto | Qué hace |
|---|---|
| Un dedo | Mueve el puntero |
| Un toque / dos toques | Clic / doble clic |
| Dos toques y mantener | Arrastra |
| Dos dedos | Desplaza, con inercia |
| Toque con dos dedos | Clic derecho |
| Pellizcar | Zoom |
| Toque con tres dedos | Clic central |
| Tres dedos arriba / abajo / a los lados | Todas las ventanas / escritorio / cambiar de ventana |

**Pantallas** muestra tus monitores tal como están puestos en la mesa: toca uno y el puntero salta a él, señalado con un anillo. Mantén pulsado uno para:

- **Apagarlo o encenderlo.** Las ventanas se quedan donde están. Solo aparece si el monitor lo permite: las teles casi nunca, y en algunos monitores hay que activar **DDC/CI** en su propio menú.
- **Desactivarlo o activarlo**, como en la configuración de Windows. Sus ventanas pasan a las otras pantallas y ya no se abre nada en él: útil si la tele está apagada. Al activarlo vuelve a su sitio.

**Apagar todas** las deja a oscuras hasta que muevas el puntero. Hace falta Orbe 0.8.0 o posterior en los dos.

## Pestañas

- **Navegación:** el panel del ratón y un mando con flechas y OK. En **Ajustes** eliges los atajos de su fila o la quitas.
- **Multimedia:** botones que se adaptan a Stremio, YouTube, Netflix, Spotify y VLC, aunque el video esté en otra pantalla y trabajes en otra ventana. En Stremio, uno abre la lista de capítulos. Los de volumen cambian solo el de ese programa, y la barra muestra por dónde va el video y permite saltar a otro punto (en Netflix solo informa; VLC 3 no la tiene).
- **Teclado:** escribir, teclas especiales y atajos.
- **Ver la pantalla:** la imagen del PC en el teléfono, para manejarlo sobre ella.
- **Archivos:** las carpetas del PC en el teléfono, para abrir algo en el PC o copiarlo en cualquiera de los dos sentidos.

## Ver la pantalla del PC

La pestaña **Ver la pantalla** muestra el monitor donde está el puntero, y la imagen es también el panel del ratón: desliza para mover el puntero y toca para hacer clic. Con **Pantallas** cambias a otro monitor, **Ver en grande** la pone a pantalla completa y **Teclado** abre un cuadro para escribir sin dejar de verla.

Los [gestos](#gestos) son los de siempre, menos pellizcar, que amplía la imagen. Ampliada, la vista sigue al puntero, y la próxima vez se abre como la dejaste.

Si prefieres que el clic vaya a donde tocas, activa **Hacer clic donde toco la imagen** en **Ajustes**. Entonces los gestos son estos:

| Sobre la imagen | Qué hace |
|---|---|
| Un toque / dos toques | Clic / doble clic en ese punto |
| Mantener | Clic derecho; si mueves el dedo, arrastra |
| Un dedo | Desplaza; con la imagen ampliada, la mueve |
| Dos dedos | Amplía o desplaza |
| Toque con dos dedos | Clic derecho |

- El PC solo capta la pantalla mientras tienes esa pestaña abierta. La imagen viaja cifrada, no se guarda y no lleva sonido.
- Si la Wi-Fi va justa, baja la calidad en vez de retrasarse.
- No se ven la pantalla de la contraseña ni los avisos de administrador de Windows, y los videos protegidos pueden salir en negro.

Hace falta Orbe 0.10.0 o posterior en los dos.

## Archivos

La pestaña **Archivos** enseña tus carpetas y discos. Entra en una carpeta y toca un archivo para:

- **Abrirlo en el PC**, con su programa de siempre: por ejemplo, una película en la tele.
- **Copiarlo al teléfono**: queda en **Descargas › Orbe**. Para copiar varios, mantén pulsado uno y toca los demás.

**Enviar** copia archivos del teléfono a la carpeta que estés viendo (o a Descargas, si no has entrado en ninguna). Si ya hay uno con ese nombre, se guardan los dos.

Las copias siguen con la pantalla apagada y, si la Wi-Fi se corta al copiar al teléfono, continúan donde iban. Mientras mueves el puntero van más despacio, para que siga fluido. Desde el teléfono no se puede borrar, mover ni cambiar de nombre nada. Hace falta Orbe 0.7.0 o posterior en los dos.

## Cambiar por dónde suena el PC

El botón del altavoz, arriba, muestra en el teléfono las salidas de sonido del PC (tele, auriculares, altavoces…) y el volumen general. Toca una y el sonido pasa a ella; en la pantalla del PC no se abre nada.

Los botones de volumen del teléfono cambian el del reproductor que esté delante y, si no hay ninguno, el general del PC. Se puede desactivar en **Ajustes**.

## Apagar, suspender o bloquear el PC

El botón ⏻ de arriba bloquea, apaga la pantalla, suspende, reinicia, apaga o cierra la sesión.

## Escribir la contraseña de Windows desde el teléfono

Con Orbe instalado, marca en su ventana **Escribir la contraseña de Windows desde el teléfono** (Windows pedirá permiso de administrador). Desde entonces, si el PC está bloqueado o recién encendido, el teléfono muestra un cuadro para escribir la contraseña o el PIN, y el ratón para moverte por esa pantalla.

- **La contraseña no se guarda**, ni en el teléfono ni en el PC: la escribes cada vez, viaja cifrada y se olvida.
- Al encender el PC, Orbe pide también a los monitores que se enciendan, si admiten **DDC/CI**.
- Mientras el PC está bloqueado no hay multimedia, sonido ni archivos: vuelven al entrar.
- Para esto se añade un servicio de Windows, que arranca antes de que entres. Al desmarcar la casilla se quita.

Hace falta Orbe 0.9.0 o posterior en los dos.

## Versiones nuevas

Orbe pregunta a GitHub una vez al día si hay una versión nueva y te avisa en el PC y en el teléfono. No envía ningún dato tuyo ni descarga nada por su cuenta. Se quita desmarcando **Avisar de versiones nuevas** en la ventana del PC.

Para actualizar, descarga la nueva y ábrela: ofrece **Actualizar** y conserva tus teléfonos.

## Si algo no va

- **El teléfono no encuentra el PC.** Comprueba que Orbe está abierto (icono junto al reloj) y que el teléfono usa el Wi-Fi de casa, no una red de invitados.
- **El puntero no responde en una ventana concreta.** Windows no deja controlar programas abiertos como administrador desde uno normal.
- **Usas Orbe sin instalar y moviste el .exe de carpeta.** Orbe volverá a pedir el permiso de Windows: es normal.
- **Para contar un fallo.** Orbe anota lo que pasa con las conexiones en `%APPDATA%\Orbe\registro.txt` (sin claves, códigos ni direcciones de tu red) y, lo de la pantalla de la contraseña, en `C:\Program Files\Orbe\registro-inicio.txt`. Adjúntalos al abrir un aviso en **Issues**.

## Seguridad

- El QR contiene un código de un solo uso y la huella del PC. El teléfono solo acepta ese PC y el PC solo acepta teléfonos emparejados.
- Todo va cifrado: TLS para las órdenes y AES-256-GCM para el movimiento.
- El permiso del firewall vale solo para este programa, su puerto y tu red local.
- Un teléfono emparejado puede ver tu pantalla, y ver y copiar los archivos a los que llega tu usuario de Windows. Empareja solo teléfonos de confianza.
- Si activas escribir la contraseña desde el teléfono, un teléfono emparejado puede usar el ratón y el teclado en la pantalla de inicio de Windows, como quien está sentado delante: sin la contraseña no entra.
- Lo que envías desde el teléfono llega marcado como descargado: Windows avisa antes de abrir un programa.
- Puedes quitar un teléfono cuando quieras desde la ventana del PC.

Los detalles están en [docs/PROTOCOLO.md](docs/PROTOCOLO.md). En [SECURITY.md](SECURITY.md) se explica cómo avisar en privado de un fallo de seguridad y cómo comprobar una descarga.

## Compilar

Hacen falta el SDK de .NET 10, un JDK 21 y el SDK de Android 36.

```powershell
.\orbe.ps1 pruebas    # todas las pruebas automáticas
.\orbe.ps1 paquetes   # deja el .exe y el .apk en la carpeta salida
```

| Carpeta | Contenido |
|---|---|
| `pc/` | Programa de Windows: C#, .NET 10, WPF |
| `movil/` | App de Android: Kotlin, Jetpack Compose |
| `docs/` | Protocolo entre los dos |

## Licencia

[GPL-3.0-or-later](LICENSE). El programa de Windows incluye .NET y [QRCoder](https://github.com/codebude/QRCoder) ([sus licencias](pc/Orbe/Assets/licencias.txt)); la app de Android, Jetpack Compose, Kotlin, [ZXing](https://github.com/zxing/zxing) y [zxing-android-embedded](https://github.com/journeyapps/zxing-android-embedded) ([sus licencias](movil/app/src/main/res/raw/licencias.txt)).

---

<a id="english"></a>

# Orbe (English)

[Español](#orbe) · **English**

Your Android phone as a mouse, keyboard and remote control for your Windows PC, over Wi-Fi. Free, no ads, no accounts and no servers: everything stays inside your home.

Both apps are available in English and Spanish.

<img src="fastlane/metadata/android/en-US/images/phoneScreenshots/1.png" width="220" alt="Navigation"> <img src="fastlane/metadata/android/en-US/images/phoneScreenshots/2.png" width="220" alt="Media"> <img src="fastlane/metadata/android/en-US/images/phoneScreenshots/3.png" width="220" alt="Keyboard">

## Install

**On the PC (64-bit Windows 10 or 11)**

1. Download `Orbe-Windows-….exe` from **Releases** and open it. If Windows says it doesn't recognize the app: **More info → Run anyway**.
2. Click **Install** and accept the administrator prompt. You only need to do this once, and afterwards you can delete the downloaded file.
3. A QR code appears. Leave it on screen.

It goes in the Start menu and is removed from **Settings › Apps**, like any other program. If you'd rather not install anything, choose **Use without installing**: it works the same from whatever folder you keep it in, except for [typing the password from your phone](#type-the-windows-password-from-your-phone).

**On the phone (Android 7 or newer)**

1. Open this same page in your phone's browser and download `Orbe-Android-….apk` from **Releases**.
2. Open it. Android will ask you to allow installs from the browser: accept and install.
3. Open **Orbe**, tap **Connect a PC** and point it at the code.

From then on, just tap the Orbe icon: it connects by itself. The phone and the PC must use the same router; the PC can be wired, and your network can stay set to "Public".

## Gestures

| Gesture | What it does |
|---|---|
| One finger | Moves the pointer |
| One tap / two taps | Click / double click |
| Tap twice and hold | Drag |
| Two fingers | Scroll, with inertia |
| Two-finger tap | Right click |
| Pinch | Zoom |
| Three-finger tap | Middle click |
| Three fingers up / down / sideways | All windows / desktop / switch window |

**Screens** shows your monitors laid out as they are on your desk: tap one and the pointer jumps to it, highlighted with a ring. Press and hold one to:

- **Turn it off or on.** Windows stay where they are. It only appears if the monitor allows it: TVs hardly ever do, and some monitors need **DDC/CI** enabled in their own menu.
- **Disconnect or reconnect it**, as in Windows settings. Its windows move to the other screens and nothing opens on it anymore: handy when the TV is off. Reconnecting puts it back in its place.

**Turn off all** leaves them dark until you move the pointer. Both sides need Orbe 0.8.0 or later.

## Tabs

- **Navigation:** the mouse pad and a remote with arrows and OK. In **Settings** you can choose the shortcuts in its row, or remove it.
- **Media:** buttons that adapt to Stremio, YouTube, Netflix, Spotify and VLC, even if the video is on another screen while you use another window. In Stremio, one opens the episode list. The volume ones change only that program, and the bar shows how far the video is and lets you jump to another point (on Netflix it is only informative; VLC 3 does not have it).
- **Keyboard:** typing, special keys and shortcuts.
- **See the screen:** the PC's picture on your phone, to control it right there.
- **Files:** the PC's folders on your phone, to open something on the PC or copy it in either direction.

## See the PC screen

The **See the screen** tab shows the monitor the pointer is on, and the picture is also the touchpad: slide to move the pointer and tap to click. Use **Screens** to switch to another monitor, **Full screen** to fill the phone, and **Keyboard** to open a box to type while you keep watching.

The [gestures](#gestures) are the usual ones, except pinching, which zooms the picture. When zoomed in, the view follows the pointer, and next time it opens the way you left it.

If you'd rather click where you tap, turn on **Click where I tap the picture** in **Settings**. The gestures are then these:

| On the picture | What it does |
|---|---|
| One tap / two taps | Click / double click at that point |
| Press and hold | Right click; if you move your finger, drag |
| One finger | Scroll; when zoomed in, moves the picture |
| Two fingers | Zoom or scroll |
| Two-finger tap | Right click |

- The PC only captures the screen while that tab is open. The picture travels encrypted, is never stored and has no sound.
- If the Wi-Fi is slow, quality drops instead of falling behind.
- The password screen and Windows administrator prompts are not shown, and protected videos may appear black.

Both sides need Orbe 0.10.0 or later.

## Files

The **Files** tab shows your folders and drives. Go into a folder and tap a file to:

- **Open it on the PC**, with its usual program: for example, a movie on the TV.
- **Copy it to the phone**: it is saved in **Downloads › Orbe**. To copy several, press and hold one and tap the others.

**Send** copies files from the phone to the folder you are viewing (or to Downloads, if you haven't entered one). If a file with that name already exists, both are kept.

Copies continue with the screen off and, if the Wi-Fi drops while copying to the phone, they pick up where they left off. They slow down while you move the pointer, so it stays smooth. Nothing can be deleted, moved or renamed from the phone. Both sides need Orbe 0.7.0 or later.

## Choose where the PC sound plays

The speaker button at the top shows the PC's sound outputs (TV, headphones, speakers…) and the master volume on your phone. Tap one and the sound moves there; nothing opens on the PC screen.

The phone's volume buttons change the volume of the player in front or, if there is none, the PC's master volume. You can turn this off in **Settings**.

## Shut down, sleep or lock the PC

The ⏻ button at the top locks, turns off the screen, sleeps, restarts, shuts down or signs out.

## Type the Windows password from your phone

With Orbe installed, tick **Type the Windows password from your phone** in its window (Windows will ask for administrator approval). From then on, when the PC is locked or has just been turned on, the phone shows a box to type the password or PIN, and the mouse to move around that screen.

- **The password is never stored**, on the phone or on the PC: you type it each time, it travels encrypted and is forgotten.
- When the PC turns on, Orbe also asks the monitors to turn on, if they support **DDC/CI**.
- While the PC is locked there is no media, sound or files: they come back when you sign in.
- This adds a Windows service, which starts before you sign in. Unticking the box removes it.

Both sides need Orbe 0.9.0 or later.

## New versions

Orbe asks GitHub once a day whether there is a new version and tells you on the PC and on the phone. It sends none of your data and downloads nothing by itself. Turn it off by unticking **Tell me about new versions** in the PC window.

To update, download the new one and open it: it offers **Update** and keeps your phones.

## Troubleshooting

- **The phone can't find the PC.** Check that Orbe is open (icon next to the clock) and that the phone is on your home Wi-Fi, not a guest network.
- **The pointer doesn't respond in a particular window.** Windows doesn't let a normal program control programs running as administrator.
- **You use Orbe without installing and moved the .exe to another folder.** Orbe will ask for the Windows permission again: that's normal.
- **Reporting a bug.** Orbe logs what happens with connections in `%APPDATA%\Orbe\registro.txt` (no keys, codes or addresses from your network) and, for the password screen, in `C:\Program Files\Orbe\registro-inicio.txt`. Attach them when you open an issue in **Issues**.

## Security

- The QR holds a one-time code and the PC's fingerprint. The phone only accepts that PC, and the PC only accepts paired phones.
- Everything is encrypted: TLS for commands and AES-256-GCM for movement.
- The firewall permission applies only to this program, its port and your local network.
- A paired phone can see your screen, and see and copy the files your Windows user has access to. Only pair phones you trust.
- If you turn on typing the password from your phone, a paired phone can use the mouse and keyboard on the Windows sign-in screen, like someone sitting in front of it: without the password it can't get in.
- What you send from the phone arrives marked as downloaded: Windows warns you before opening a program.
- You can remove a phone at any time from the PC window.

The details are in [docs/PROTOCOL.md](docs/PROTOCOL.md). [SECURITY.md](SECURITY.md) explains how to report a vulnerability privately and how to check a download.

## Build

You need the .NET 10 SDK, JDK 21 and Android SDK 36.

```powershell
.\orbe.ps1 pruebas    # all automated tests
.\orbe.ps1 paquetes   # puts the .exe and .apk in the salida folder
```

| Folder | Contents |
|---|---|
| `pc/` | Windows program: C#, .NET 10, WPF |
| `movil/` | Android app: Kotlin, Jetpack Compose |
| `docs/` | Protocol between the two |

## License

[GPL-3.0-or-later](LICENSE). The Windows program includes .NET and [QRCoder](https://github.com/codebude/QRCoder) ([their licenses](pc/Orbe/Assets/licencias.txt)); the Android app, Jetpack Compose, Kotlin, [ZXing](https://github.com/zxing/zxing) and [zxing-android-embedded](https://github.com/journeyapps/zxing-android-embedded) ([their licenses](movil/app/src/main/res/raw/licencias.txt)).

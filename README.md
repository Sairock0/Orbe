# Orbe

**Español** · [English](#english)

Tu teléfono Android como ratón, teclado y mando a distancia de tu PC con Windows, por Wi-Fi. Gratis, sin anuncios, sin cuentas y sin servidores: todo queda dentro de tu casa.

Las dos apps están en español y en inglés.

## Instalar

**En el PC (Windows 10 u 11 de 64 bits)**

1. Descarga `Orbe-Windows-….exe` desde **Releases** y guárdalo en una carpeta fija, por ejemplo `Documentos\Orbe`.
2. Ábrelo. Si Windows avisa de que no conoce la app: **Más información → Ejecutar de todas formas**.
3. Pulsa **Permitir** y acepta el aviso de administrador. Solo hace falta una vez.
4. Aparece un código QR. Déjalo a la vista.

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

**Ir a la TV** lleva el puntero de un salto a la tele y lo señala con un anillo.

## Encender el PC desde el teléfono

El botón ⏻ de arriba bloquea, apaga la pantalla, suspende, reinicia, apaga o cierra la sesión.
Con el PC apagado o suspendido, en la lista de PC aparece ⏻ para encenderlo. Para que funcione:

1. El PC conectado por **cable** al router (por Wi-Fi casi ninguna tarjeta lo permite) y el teléfono en el Wi-Fi de ese router.
2. Conectar una vez con Orbe 0.3.0 o posterior, para que el teléfono aprenda la dirección de la tarjeta de red.
3. En el PC, marcar **Abrir Orbe al iniciar Windows**. Si Windows pide contraseña al arrancar, Orbe espera a que entres.
4. Si no enciende tras apagarlo: en el administrador de dispositivos, la tarjeta de red debe tener activado
   **Wake on Magic Packet**, y en la BIOS, **Wake on LAN** (a veces se llama "Power On by PCI-E").

## Si algo no va

- **El teléfono no encuentra el PC.** Comprueba que Orbe está abierto (icono junto al reloj) y que el teléfono usa el Wi-Fi de casa, no una red de invitados.
- **El puntero no responde en una ventana concreta.** Windows no deja controlar programas abiertos como administrador desde uno normal.
- **Moviste el .exe de carpeta.** Orbe volverá a pedir el permiso de Windows: es normal.
- **Para contar un fallo.** Orbe anota lo que pasa con las conexiones en `%APPDATA%\Orbe\registro.txt` (sin claves ni códigos). Adjúntalo al abrir un aviso en **Issues**.

## Seguridad

- El QR contiene un código de un solo uso y la huella del PC. El teléfono solo acepta ese PC y el PC solo acepta teléfonos emparejados.
- Todo va cifrado: TLS para las órdenes y AES-256-GCM para el movimiento.
- El permiso del firewall vale solo para este programa, su puerto y tu red local.
- Puedes quitar un teléfono cuando quieras desde la ventana del PC.

Los detalles están en [docs/PROTOCOLO.md](docs/PROTOCOLO.md).

## Hoja de ruta

- [x] Conexión, ratón, gestos, teclado, teclas multimedia, saltos de 10 segundos y salto a la TV
- [x] Multimedia por programa: Stremio, YouTube, Netflix, Spotify y VLC
- [ ] Plex y Kodi
- [x] Apagar, reiniciar, suspender, bloquear y encender (Wake-on-LAN)
- [ ] Archivos: navegar, abrir, descargar y subir
- [ ] Ver y tocar la pantalla del PC
- [ ] Instalador y avisos de versión nueva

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

[GPL-3.0-or-later](LICENSE). Usa [QRCoder](https://github.com/codebude/QRCoder) (MIT), [ZXing](https://github.com/zxing/zxing), [zxing-android-embedded](https://github.com/journeyapps/zxing-android-embedded) y Jetpack Compose (Apache 2.0).

---

<a id="english"></a>

# Orbe (English)

[Español](#orbe) · **English**

Your Android phone as a mouse, keyboard and remote control for your Windows PC, over Wi-Fi. Free, no ads, no accounts and no servers: everything stays inside your home.

Both apps are available in English and Spanish.

## Install

**On the PC (64-bit Windows 10 or 11)**

1. Download `Orbe-Windows-….exe` from **Releases** and save it in a permanent folder, for example `Documents\Orbe`.
2. Open it. If Windows says it doesn't recognize the app: **More info → Run anyway**.
3. Click **Allow** and accept the administrator prompt. You only need to do this once.
4. A QR code appears. Leave it on screen.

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

**Go to TV** jumps the pointer straight to the TV and highlights it with a ring.

## Turn on the PC from your phone

The ⏻ button at the top locks, turns off the screen, sleeps, restarts, shuts down or signs out.
When the PC is off or asleep, a ⏻ appears next to it in the PC list to turn it on. For this to work:

1. The PC must be connected to the router by **cable** (almost no Wi-Fi card supports it), and the phone on that router's Wi-Fi.
2. Connect once with Orbe 0.3.0 or later, so the phone learns the network card's address.
3. On the PC, check **Open Orbe when Windows starts**. If Windows asks for a password at startup, Orbe waits until you sign in.
4. If it doesn't turn on after shutting down: in Device Manager, the network card must have
   **Wake on Magic Packet** enabled, and in the BIOS, **Wake on LAN** (sometimes called "Power On by PCI-E").

## Troubleshooting

- **The phone can't find the PC.** Check that Orbe is open (icon next to the clock) and that the phone is on your home Wi-Fi, not a guest network.
- **The pointer doesn't respond in a particular window.** Windows doesn't let a normal program control programs running as administrator.
- **You moved the .exe to another folder.** Orbe will ask for the Windows permission again: that's normal.
- **Reporting a bug.** Orbe logs what happens with connections in `%APPDATA%\Orbe\registro.txt` (no keys or codes). Attach it when you open an issue in **Issues**.

## Security

- The QR holds a one-time code and the PC's fingerprint. The phone only accepts that PC, and the PC only accepts paired phones.
- Everything is encrypted: TLS for commands and AES-256-GCM for movement.
- The firewall permission applies only to this program, its port and your local network.
- You can remove a phone at any time from the PC window.

The details are in [docs/PROTOCOL.md](docs/PROTOCOL.md).

## Roadmap

- [x] Connection, mouse, gestures, keyboard, media keys, 10-second skips and jump to TV
- [x] Per-app media controls: Stremio, YouTube, Netflix, Spotify and VLC
- [ ] Plex and Kodi
- [x] Shut down, restart, sleep, lock and turn on (Wake-on-LAN)
- [ ] Files: browse, open, download and upload
- [ ] See and touch the PC screen
- [ ] Installer and new-version notices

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

[GPL-3.0-or-later](LICENSE). Uses [QRCoder](https://github.com/codebude/QRCoder) (MIT), [ZXing](https://github.com/zxing/zxing), [zxing-android-embedded](https://github.com/journeyapps/zxing-android-embedded) and Jetpack Compose (Apache 2.0).

# Orbe

Tu teléfono Android como ratón, teclado y mando a distancia de tu PC con Windows, por Wi-Fi. Gratis, sin anuncios, sin cuentas y sin servidores: todo queda dentro de tu casa.

*Use your Android phone as a touchpad, keyboard and remote for your Windows PC. The app and the PC program are available in English and Spanish.*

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
- [ ] Multimedia por programa: Stremio, YouTube, Netflix, Spotify y VLC; después Plex y Kodi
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

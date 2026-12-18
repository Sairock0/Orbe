# Plan de Orbe

Control del PC con Windows desde un teléfono Android, por Wi-Fi. Gratis y de código abierto (GPL-3.0).
Lo más importante es que el puntero vaya fluido; ante la duda, eso gana a añadir funciones.

Se marca `[x]` cuando está publicado en una versión.

## Fase 1: conexión, ratón y teclado ✅ (0.1.0 – 0.2.0)

- [x] Emparejar con un código QR de un solo uso, conexión cifrada (TLS + AES-GCM)
- [x] Reconexión automática, y encontrar al PC si el router le cambia la dirección
- [x] Touchpad: mover, clic, doble clic, arrastrar, desplazar con inercia, zoom, clic derecho y central
- [x] Gestos de tres dedos: todas las ventanas, escritorio, cambiar de ventana
- [x] Puntero con la velocidad y la aceleración de Windows, como un ratón (0.2.0); un tercio más rápido (0.4.0)
- [x] Puntero a ritmo fijo aunque la Wi-Fi entregue el movimiento a golpes (0.4.1)
- [x] Teclado: escribir, atajos, teclas especiales y de función
- [x] Teclado ordenado por secciones, con todas las teclas a la vista (0.4.1)
- [x] Botón "Ir a la TV" (la TV es el tercer monitor) y anillo que señala el puntero
- [x] Vertical y horizontal, español e inglés, Android 7 o posterior
- [x] Permiso del firewall solo para la red local, sin cambiar la red a "Privada"
- [x] Publicado en GitHub Releases para instalar sin cable
- [x] Registro de conexiones en `%APPDATA%\Orbe\registro.txt` (0.1.1)

## Fase 2: multimedia ✅ (0.4.0)

- [x] Reproducir/pausar, anterior, siguiente y volumen (teclas multimedia)
- [x] Atrasar y adelantar 10 segundos (0.2.0)
- [x] Controles propios de cada programa: Stremio, YouTube, Netflix, Spotify en el navegador y VLC (0.4.0)
- [x] Saber qué se está reproduciendo (título) y mostrarlo en el teléfono (0.4.0)
- [x] Panel pequeño en Multimedia para elegir subtítulos y audio sin cambiar de pestaña; Subtítulos abre el menú en Stremio (0.4.1)
- [x] Volumen propio de Spotify, YouTube, Netflix y VLC en el mezclador de Windows (0.4.2)
- [x] "Ver ventanas" en el teclado abre la vista de todas las ventanas, Win+Tab (0.4.2)
- [ ] Confirmar con el PC real los atajos de cada programa
- [ ] Después: Plex y Kodi

## Fase 3: encendido ✅ (0.3.0)

- [x] Bloquear, apagar la pantalla, suspender, reiniciar, apagar y cerrar sesión (0.3.0)
- [x] Encender el PC desde el teléfono (Wake-on-LAN), solo dentro de casa (0.3.0)
- [ ] Confirmar con el PC real que enciende desde apagado y desde suspendido

## Fase 4: archivos

- [ ] Navegar por las carpetas del PC
- [ ] Abrir un archivo en el PC
- [ ] Pasar archivos del PC al teléfono y del teléfono al PC
- (No se borra ni se mueve nada: decidido así)

## Fase 5: ver la pantalla

- [ ] Ver la pantalla del PC en una pestaña aparte
- [ ] Tocar sobre ella para hacer clic
- Solo si no hace pesada la app: la fluidez del touchpad va primero

## Fase 6: acabado

- [ ] Instalador para Windows y avisos de versión nueva
- [ ] Revisar textos en español e inglés
- [ ] Publicación más amplia (por ejemplo F-Droid)

## Más adelante, si hace falta

- [ ] Bluetooth como alternativa al Wi-Fi

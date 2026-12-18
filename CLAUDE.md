# Orbe

Control remoto del PC (Windows 10/11) desde Android, por Wi-Fi. Dos programas que hablan entre sí:
`pc/` (C#, .NET 10, WPF) y `movil/` (Kotlin, Jetpack Compose). El plan y su avance están en [PLAN.md](PLAN.md);
el protocolo, en [docs/PROTOCOLO.md](docs/PROTOCOLO.md).

## Con quién trabajas

- El dueño es principiante: quiere la app hecha y probada, no lecciones. Respóndele **en español**, claro y breve.
- Prioridad absoluta: que el puntero vaya fluido. Una función que lo empeore no entra.
- En commits, versiones y PR **solo aparece él como autor**: nada de `Co-Authored-By: Claude` ni "Generated with Claude Code".
- **Avisarle y esperar su sí antes de publicar cada versión** en GitHub.

## Estructura

| Ruta | Qué hay |
|---|---|
| `pc/Orbe/Net` | Servidor: TLS para órdenes, UDP cifrado para el movimiento, descubrimiento |
| `pc/Orbe/Input` | Ratón y teclado con `SendInput`; mapa de monitores |
| `pc/Orbe/Security` | Configuración, identidad (certificado con DPAPI), emparejamiento |
| `pc/Orbe/Platform` | Firewall, arranque con Windows, opciones, registro |
| `pc/Orbe/UI` | Ventana con el QR, textos es/en |
| `pc/Orbe.Tests` | Pruebas xunit (servidor real en 127.0.0.1 y un teléfono de prueba) |
| `movil/app/src/main/java/app/orbe` | `net/` conexión, `input/` gestos, `ui/` pantallas |
| `VERSION` | Número único de versión para las dos apps |

## Herramientas y órdenes

Las herramientas están fuera del sistema, en `%USERPROFILE%\.orbe-herramientas` (no en el PATH).
En Git Bash, cargarlas antes con `. "$HOME/.orbe-herramientas/entorno.sh"`. `gh` está en `.orbe-herramientas\gh\bin\gh.exe`.

```powershell
.\orbe.ps1 pruebas    # pruebas del PC y de Android
.\orbe.ps1 paquetes   # .exe y .apk firmados en salida\
```

- La clave de firma de Android está en `%USERPROFILE%\.orbe-firma` (`ORBE_FIRMA` apunta a `firma.properties`).
  Nunca va al repositorio ni se muestra su contraseña. Si se pierde, los teléfonos no podrán actualizar.
- Gradle: usar `--no-daemon` cuando la salida va por una tubería; si no, la orden no termina.

## Reglas del código

- Textos visibles en español e inglés: `UI/Texts.cs` en el PC, `res/values` y `res/values-es` en Android.
- Android mínimo 7 (minSdk 24). Probar al menos en Android 12, que es el teléfono del dueño.
- Comentarios en español, solo para el porqué.
- La red del PC nunca corre en el hilo de la ventana (por eso falló la 0.1.0).
- El puntero va por UDP como **totales acumulados**; los clics llevan esos totales para no adelantarse.
  El PC lo mueve de forma relativa para que Windows aplique su aceleración.
- Un cambio de protocolo debe seguir funcionando con la versión anterior del otro lado
  (los campos desconocidos se ignoran) y se documenta en `docs/PROTOCOLO.md` y en su versión inglesa `docs/PROTOCOL.md`.

## Probar sin molestar en el PC del dueño

- No robar el foco ni abrir ventanas activas: usar la versión Debug con `--simulate` (solo escucha en 127.0.0.1
  y anota en `entrada.log` en vez de mover el ratón) y `--pair-file <archivo>` (ventana sin foco, deja el enlace del QR).
  Añadir `--data <carpeta temporal>` y `--port 486xx`; `--no-firewall` evita el panel del permiso.
- Un `.exe` nuevo que escuche en la red hace que Windows muestre su aviso de firewall: evitarlo.
- No adjuntar depuradores al Orbe que el dueño tiene abierto (en 0.1.0 eso lo cerró).
- Emulador: `emulator -avd orbe12 -no-window ...`; en el enlace del QR cambiar `h=` por `10.0.2.2`.

## Publicar una versión (solo tras el sí del dueño)

1. Subir `VERSION`, actualizar `PLAN.md`, pasar `.\orbe.ps1 pruebas` y `.\orbe.ps1 paquetes`.
2. Commit y push a `main` (sin atribución a Claude). Git usa `gh` como credencial:
   `git -c credential.helper= -c credential.helper="!'<ruta de gh.exe>' auth git-credential" push`.
3. `gh release create vX.Y.Z` como **borrador** con los dos archivos, comprobar las huellas SHA-256,
   y después `gh release edit --draft=false --latest`. Descargar sin sesión para confirmar.
4. Notas de la versión, README y protocolo siempre en español y en inglés (la parte inglesa debajo, tras `---`).

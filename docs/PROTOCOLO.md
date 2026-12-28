# Protocolo de Orbe, versión 1

**Español** · [English](PROTOCOL.md)

El PC escucha en el puerto **48620**, por TCP y UDP. Los números van en orden de red (big-endian) y los binarios en texto usan base64url sin relleno.

## Emparejar

El QR contiene `orbe://pair?v=1&id=…&n=…&h=…&p=…&f=…&t=…`

| Campo | Significado |
|---|---|
| `id` | Identificador del PC (16 bytes) |
| `n` | Nombre del PC |
| `h` | Direcciones IPv4 separadas por comas |
| `p` | Puerto |
| `f` | SHA-256 del certificado del PC |
| `t` | Código de un solo uso (16 bytes). Caduca a los 5 minutos o al cerrar la ventana |

El teléfono abre TLS 1.2 o 1.3 y **solo acepta un certificado con la huella `f`**. No intervienen autoridades externas.

## Órdenes (TCP con TLS)

Cada mensaje: longitud `u32` (tipo + contenido), tipo `u8`, contenido. El tipo 1 es JSON en UTF-8; el 2, un trozo de archivo (ver [Archivos](#archivos-tcp-con-tls-desde-070)); del 3 al 5, la imagen de la pantalla (ver [Ver la pantalla](#ver-la-pantalla-tcp-con-tls-desde-0100)); los tipos desconocidos se ignoran.

El primer mensaje del teléfono es uno de estos. Antes de aceptarlo, el PC no obedece ninguna orden:

```json
{"t":"pair","v":1,"id":"<teléfono>","token":"<t del QR>","name":"Android"}
{"t":"auth","v":1,"id":"<teléfono>","secret":"<clave guardada>"}
```

El PC responde `hello` o `{"t":"denied","why":"token|unknown|version|locked"}`. El `hello` trae `secret` (solo al emparejar), `pc` (con `version` desde 0.9.0), `lock` y `latest` (desde 0.9.0, ver [Pantalla de la contraseña](#pantalla-de-la-contraseña-desde-090)), `displays`, `disabled` (desde 0.8.0), `cursor`, `udp` con el identificador de sesión y la clave AES, `files`: 1 si el PC atiende conexiones de archivos (desde 0.7.0), y `view`: 1 si deja ver la pantalla (desde 0.10.0). El PC guarda únicamente el SHA-256 de `secret`.

| Del teléfono | Campos |
|---|---|
| `btn` | `b`: `l`, `r`, `m`; `a`: `click`, `down`, `up`; más los totales |
| `ptr` | Solo los totales. Se usa si el UDP no llega |
| `zoom` | `d`: pasos |
| `key` | `k`: nombre de la tecla; `m`: modificadores; `a`: `down` o `up` para mantener |
| `text` | `text`, `m` |
| `jump` | `d`: monitor |
| `at` | Lleva el puntero a un punto del monitor `d`: `x` e `y`, de 0 a 65535 a lo ancho y a lo alto. Se usa al tocar la imagen de la pantalla; el clic va después, en `btn` (desde 0.10.0) |
| `screen` | `a`: `on` u `off`, encender o apagar el monitor `d` por su cable (DDC/CI), sin que Windows deje de contar con él; `enable` o `disable`, que Windows lo use o no; o `look`, volver a preguntar a los monitores si están encendidos. El PC manda `displays` si algo salió bien y después contesta siempre con `screen` (desde 0.8.0) |
| `seek` | `n`: el video, tal como vino en `time`; `v`: posición en milisegundos. Si ya no es ese video o no admite saltos, no hace nada. El PC contesta siempre con `time` (desde 0.6.0) |
| `media` | `a`: `play`, `prev`, `next`, `back`, `forward`, `fullscreen`, `subtitles`, `audio`, `episodes` (la lista de capítulos, desde 0.7.1) o `skip`. El PC la traduce al atajo del reproductor de delante (desde 0.4.0). Si delante no hay ninguno, va al que tenga un video detrás o en otra pantalla: lo que se puede se le pide a través de Windows, y para lo demás se pone delante su ventana (desde 0.7.1). También `volup`, `voldown` y `mute`: el volumen propio del programa (Spotify, YouTube, Netflix, VLC) en el mezclador de Windows, o el general si no tiene; el teléfono solo las manda si vienen en `can` (desde 0.4.2; Stremio, desde 0.5.1). Con `app`: 1 nunca se toca el general: si delante no hay un reproductor, vale el reproductor o navegador que suene de fondo, y el PC contesta con `volume` (desde 0.5.1) |
| `sound` | `a`: `output` con `d`, la salida de sonido a la que pasar; `level` con `v`, el volumen general de 0 a 100; o `mute` con `on`, 1 o 0 (desde 0.5.0) |
| `power` | `a`: `lock`, `screen`, `sleep`, `restart`, `shutdown` o `signout` (desde 0.3.0) |
| `signin` | `text`: la contraseña o el PIN de Windows. El PC la escribe, pulsa Intro y contesta con `signin` (desde 0.9.0) |
| `ping` | `n` |

| Del PC | Campos |
|---|---|
| `pong` | `n`; `u`: última secuencia recibida por UDP |
| `udpok` | Llegó el primer paquete UDP |
| `cursor` | `d`: monitor donde está el puntero |
| `displays` | `list`: cambió la configuración de pantallas. De cada una: `id`, `name`, `w`, `h`, `primary`, `tv`; desde 0.6.0, `x` e `y`, su sitio en el escritorio de Windows, y desde 0.8.0, `on`: si está encendido, o `null` si el monitor no contesta a esas órdenes o aún no se le preguntó. `disabled` (desde 0.8.0): las enchufadas que Windows no usa, con `id`, `name` y `tv` |
| `screen` | Respuesta a `screen`: los mismos `a` y `d`, y `ok`. La última pantalla en uso no se puede desactivar (desde 0.8.0) |
| `time` | Por dónde va el video: `n`, un número que cambia con cada video; `pos` y `dur`, en milisegundos (`dur`: 0 si no se sabe); `playing`; `rate`, la velocidad; y `seek`, si admite saltos. Se manda solo cuando cambia algo que el teléfono no puede calcular contando el tiempo, y también va en el `hello` (desde 0.6.0) |
| `media` | `app` (`stremio`, `youtube`, `netflix`, `vlc`, `spotify` o vacío), `name`, `can`: acciones que entiende, `title` y `artist` si se saben. Es el reproductor de delante o, desde 0.7.1, el que tenga un video detrás o en otra pantalla. También va en el `hello` (desde 0.4.0) |
| `volume` | Respuesta a `media` con `app`: 1. `name`: programa al que se le cambió el volumen, o `null` si no suena ninguno; `level`, de 0 a 100, y `muted` (desde 0.5.1) |
| `sound` | `outputs`: salidas conectadas, con `id`, `name`, `device` (el aparato) y `kind` (`screen`, `headphones`, `speakers` o `digital`); `now`: la que está en uso; `level` y `muted`. Se manda al cambiar algo y también va en el `hello`, donde es `null` si Windows no responde (desde 0.5.0) |
| `lock` | `on`: el PC pide la contraseña de Windows; `type`: se puede escribir desde el teléfono (desde 0.9.0) |
| `signin` | `why`: `null` si Windows dejó entrar; si no, `wrong` (sigue bloqueado), `field` (no se encontró el cuadro de la contraseña), `open` (ya no hacía falta) o `busy` (aún se está escribiendo otra) (desde 0.9.0) |
| `latest` | `v`: la última versión de Orbe publicada, si es más nueva que la del PC. El teléfono no pregunta a Internet (desde 0.9.0) |

Si el PC no recibe nada en 12 segundos, cierra la sesión y suelta lo que estuviera pulsado.

## Pantalla de la contraseña (desde 0.9.0)

Un programa normal no puede tocar la pantalla de la contraseña, y Orbe no se abre hasta que alguien entra. Si se activa en la ventana del PC, un servicio de Windows abre otro Orbe en esa pantalla mientras se pide la contraseña. Usa **el mismo puerto y la misma identidad**: al bloquear o desbloquear se corta la conexión y el teléfono vuelve a conectar como siempre.

Ahí `lock` llega como `{"on":true,"type":true}` y solo se atiende a `btn`, `ptr`, `key`, `text`, `jump`, `ping`, `signin`, `screen` (`look`, `on` y `off`) y `power` (`screen`, `sleep`, `restart` y `shutdown`). Emparejar, las conexiones de archivos y ver la pantalla se rechazan con `locked`; una copia que ya estuviera en marcha sigue, y la imagen se corta.

La contraseña solo se escribe si Windows la sigue pidiendo, si lo que se ve es su pantalla y si el cursor no está en un cuadro que no sea de contraseña. No se guarda ni se anota. Con el PC abierto, `signin` no escribe nada.

Para reconocer a los teléfonos antes de que nadie entre, el servicio lee `inicio.bin`, en la carpeta de datos de Orbe: la identidad del PC y los SHA-256 de `secret`, cifrados con DPAPI para ese PC. Solo existe con esta opción activada.

## Archivos (TCP con TLS, desde 0.7.0)

Van por **otra conexión** al mismo puerto, para que una copia grande o un disco lento nunca hagan esperar a un clic. El teléfono la abre cuando hace falta y empieza con:

```json
{"t":"files","v":1,"id":"<teléfono>","secret":"<clave guardada>"}
```

El PC responde `{"t":"files","v":1}` o `denied`. Después atiende las peticiones de una en una, y cierra la conexión si pasa un minuto sin ninguna. Un fallo se contesta con `{"t":"error","why":…}`: `access`, `missing`, `busy`, `full`, `toobig`, `changed`, `open`, `disk` o `bad`.

| Petición | Respuesta |
|---|---|
| `roots` | `roots`: `places`, las carpetas conocidas (`k`: `desktop`, `downloads`, `documents`, `pictures`, `videos` o `music`; `path`), y `drives`, los discos (`path`, `n`: etiqueta, `s`: tamaño, `f`: libre; 0 si no contestó a tiempo) |
| `list`: `path` | Uno o varios `list` con `items`: `n` (nombre), `d`: 1 si es carpeta, `s` (tamaño) y `m` (fecha, en milisegundos). `more`: 1 si viene otro detrás; `cut`: 1 si había más de 20 000 y faltan. Sin orden, y sin lo oculto ni lo del sistema |
| `open`: `path` | `done`. El archivo se abre en el PC con su programa de siempre |
| `get`: `path`, `from` | `file` con `s` (tamaño) y `m` (fecha), y a continuación el contenido desde el byte `from` |
| `put`: `path` (carpeta; vacía: Descargas), `name`, `s`, `m` | `go`; el teléfono manda el contenido, y el PC responde `done` con `name`, el nombre con el que quedó. `s` solo sirve para reservar el sitio (negativo: no se sabe) |

El contenido viaja en mensajes de **tipo 2**, con un trozo de hasta 64 KB cada uno. Al enviar al PC, un trozo vacío significa "ya está todo". Para cancelar, se cierra la conexión.

Las rutas tienen que ser completas y de un disco o una carpeta de red. Lo que llega se escribe con un nombre provisional y recibe el suyo cuando está entero; nunca sustituye a otro archivo: `foto (1).jpg`. No hay ninguna orden para borrar, mover ni cambiar nombres.

## Ver la pantalla (TCP con TLS, desde 0.10.0)

También va por **su propia conexión**, abierta solo mientras se mira. El teléfono empieza con el monitor que quiere ver (`d`; vacío, el principal) y el tamaño más grande que sabe mostrar:

```json
{"t":"view","v":1,"id":"<teléfono>","secret":"<clave guardada>","d":"<monitor>","w":1920,"h":1080}
```

El PC responde `{"t":"view","v":1}` o `denied`. Cada teléfono tiene una sola: al abrir otra se cierra la anterior. También se cierra al bloquear el PC o al quitar el teléfono.

| Del PC | Contenido |
|---|---|
| `size` (JSON) | Empieza un vídeo nuevo: `d`, el monitor; `w` y `h`, el tamaño del vídeo; `pw` y `ph`, el del monitor en píxeles; `hw`, si lo codifica la tarjeta gráfica. La cuenta de imágenes vuelve a cero |
| `wait` (JSON) | Windows no deja mirar ahora (un aviso de administrador, un cambio de resolución). El PC sigue intentándolo |
| `fail` (JSON) | No se puede: `why`, `unsupported` o `error` |
| Tipo 3 | Una imagen: 1 byte (1 si está completa y no depende de las anteriores) y H.264 en formato Annex B |
| Tipo 4 | El puntero, que no va dibujado en el vídeo: 1 byte (1 si se ve) y `x` e `y` (`i32`), la esquina de su dibujo en píxeles del monitor. Se repite cada 2 segundos aunque nada cambie: es la señal de vida |
| Tipo 5 | El dibujo del puntero: ancho y alto (`u16`) y sus píxeles RGBA, con el color ya multiplicado por la transparencia |

| Del teléfono | Campos |
|---|---|
| `got` | `n`: imágenes recibidas desde el último `size`. Con 3 sin contestar, el PC no manda más: una red lenta se salta imágenes en vez de acumular retraso. Si tardan, baja la calidad. Con la pantalla quieta se repite, como señal de vida |
| `show` | `d`: pasar a otro monitor |
| `whole` | Pide una imagen completa |

Si el PC no recibe nada en 12 segundos, cierra. Tocar la imagen no va por aquí, sino por la conexión de órdenes, con `at` y `btn`.

## Movimiento (UDP)

Se envían **totales acumulados**, no pasos. Si un paquete se pierde, el siguiente trae todo lo que faltaba; si llega tarde, se descarta por su secuencia. Los clics llevan los mismos totales, así que nunca ocurren antes que el movimiento anterior.

| Bytes | Contenido |
|---|---|
| 0–3 | `O` `R`, versión 1, tipo 1 |
| 4–11 | Sesión |
| 12–19 | Secuencia. Hace de nonce (precedida de 4 ceros) y siempre crece |
| 20–35 | Cifrado: `x`, `y`, rueda `x`, rueda `y` (`i32`) |
| 36–51 | Sello AES-256-GCM, que también protege la cabecera |

`x` e `y` van en 1/64 de "cuenta" de ratón: el PC los envía a Windows como movimiento relativo, así que se aplican la velocidad y la aceleración del puntero de Windows. En la rueda, 120 es un paso. Los totales dan la vuelta al desbordarse.

## Encontrar un PC que cambió de dirección (UDP)

El teléfono difunde `O R 1 2` + id del PC + 8 bytes al azar. Solo responde ese PC, con `O R 1 3` + lo mismo + puerto `u16`. La respuesta no es de fiar por sí sola: después se comprueba el certificado como siempre.

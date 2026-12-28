# Orbe protocol, version 1

[Español](PROTOCOLO.md) · **English**

The PC listens on port **48620**, over TCP and UDP. Numbers are in network order (big-endian), and binary values inside text use unpadded base64url.

## Pairing

The QR contains `orbe://pair?v=1&id=…&n=…&h=…&p=…&f=…&t=…`

| Field | Meaning |
|---|---|
| `id` | PC identifier (16 bytes) |
| `n` | PC name |
| `h` | Comma-separated IPv4 addresses |
| `p` | Port |
| `f` | SHA-256 of the PC's certificate |
| `t` | One-time code (16 bytes). Expires after 5 minutes or when the window closes |

The phone opens TLS 1.2 or 1.3 and **only accepts a certificate with fingerprint `f`**. No external certificate authorities are involved.

## Commands (TCP over TLS)

Each message: length `u32` (type + content), type `u8`, content. Type 1 is UTF-8 JSON; type 2, a piece of a file (see [Files](#files-tcp-over-tls-since-070)); types 3 to 5, the picture of the screen (see [Seeing the screen](#seeing-the-screen-tcp-over-tls-since-0100)); unknown types are ignored.

The phone's first message is one of these. Until it is accepted, the PC obeys no command:

```json
{"t":"pair","v":1,"id":"<phone>","token":"<t from the QR>","name":"Android"}
{"t":"auth","v":1,"id":"<phone>","secret":"<stored key>"}
```

The PC replies `hello` or `{"t":"denied","why":"token|unknown|version|locked"}`. The `hello` carries `secret` (only when pairing), `pc` (with `version` since 0.9.0), `lock` and `latest` (since 0.9.0, see [Password screen](#password-screen-since-090)), `displays`, `disabled` (since 0.8.0), `cursor`, `udp` with the session identifier and the AES key, `files`: 1 if the PC serves file connections (since 0.7.0), and `view`: 1 if it lets the screen be seen (since 0.10.0). The PC stores only the SHA-256 of `secret`.

| From the phone | Fields |
|---|---|
| `btn` | `b`: `l`, `r`, `m`; `a`: `click`, `down`, `up`; plus the totals |
| `ptr` | Only the totals. Used if UDP doesn't get through |
| `zoom` | `d`: steps |
| `key` | `k`: key name; `m`: modifiers; `a`: `down` or `up` to hold |
| `text` | `text`, `m` |
| `jump` | `d`: monitor |
| `at` | Moves the pointer to a point on monitor `d`: `x` and `y`, from 0 to 65535 across and down. Used when the picture of the screen is tapped; the click follows, in `btn` (since 0.10.0) |
| `screen` | `a`: `on` or `off`, turn monitor `d` on or off through its cable (DDC/CI), while Windows keeps counting on it; `enable` or `disable`, whether Windows uses it; or `look`, ask the monitors again if they are on. The PC sends `displays` if it worked and then always replies with `screen` (since 0.8.0) |
| `seek` | `n`: the video, exactly as received in `time`; `v`: position in milliseconds. If it is no longer that video or it does not support seeking, nothing happens. The PC always answers with `time` (since 0.6.0) |
| `media` | `a`: `play`, `prev`, `next`, `back`, `forward`, `fullscreen`, `subtitles`, `audio`, `episodes` (the episode list, since 0.7.1) or `skip`. The PC translates it into the shortcut of the player in front (since 0.4.0). If there is none in front, it goes to the one with a video behind or on another screen: whatever Windows allows is asked through it, and for the rest its window is brought to the front (since 0.7.1). Also `volup`, `voldown` and `mute`: the program's own volume (Spotify, YouTube, Netflix, VLC) in the Windows volume mixer, or the master volume if it has none; the phone only sends them if they are listed in `can` (since 0.4.2; Stremio, since 0.5.1). With `app`: 1 the master volume is never touched: if there is no player in front, the player or browser playing in the background is used, and the PC replies with `volume` (since 0.5.1) |
| `sound` | `a`: `output` with `d`, the sound output to switch to; `level` with `v`, the master volume from 0 to 100; or `mute` with `on`, 1 or 0 (since 0.5.0) |
| `power` | `a`: `lock`, `screen`, `sleep`, `restart`, `shutdown` or `signout` (since 0.3.0) |
| `signin` | `text`: the Windows password or PIN. The PC types it, presses Enter and replies with `signin` (since 0.9.0) |
| `ping` | `n` |

| From the PC | Fields |
|---|---|
| `pong` | `n`; `u`: last sequence received over UDP |
| `udpok` | The first UDP packet arrived |
| `cursor` | `d`: monitor the pointer is on |
| `displays` | `list`: the display configuration changed. For each one: `id`, `name`, `w`, `h`, `primary`, `tv`; since 0.6.0, `x` and `y`, its place on the Windows desktop, and since 0.8.0, `on`: whether it is on, or `null` if the monitor does not answer those commands or has not been asked yet. `disabled` (since 0.8.0): the ones plugged in that Windows is not using, with `id`, `name` and `tv` |
| `screen` | Reply to `screen`: the same `a` and `d`, and `ok`. The last screen in use cannot be disabled (since 0.8.0) |
| `time` | How far the video is: `n`, a number that changes with each video; `pos` and `dur`, in milliseconds (`dur`: 0 if unknown); `playing`; `rate`, the speed; and `seek`, whether it supports seeking. It is sent only when something changes that the phone cannot work out by counting time, and it is also in the `hello` (since 0.6.0) |
| `media` | `app` (`stremio`, `youtube`, `netflix`, `vlc`, `spotify` or empty), `name`, `can`: actions it understands, `title` and `artist` when known. It is the player in front or, since 0.7.1, the one with a video behind or on another screen. Also sent in `hello` (since 0.4.0) |
| `volume` | Reply to `media` with `app`: 1. `name`: program whose volume changed, or `null` if none is playing; `level`, from 0 to 100, and `muted` (since 0.5.1) |
| `sound` | `outputs`: connected outputs, with `id`, `name`, `device` (the hardware) and `kind` (`screen`, `headphones`, `speakers` or `digital`); `now`: the one in use; `level` and `muted`. Sent when something changes and also in `hello`, where it is `null` if Windows does not answer (since 0.5.0) |
| `lock` | `on`: the PC is asking for the Windows password; `type`: it can be typed from the phone (since 0.9.0) |
| `signin` | `why`: `null` if Windows let you in; otherwise `wrong` (still locked), `field` (the password box was not found), `open` (no longer needed) or `busy` (another one is still being typed) (since 0.9.0) |
| `latest` | `v`: the latest published version of Orbe, if newer than the PC's. The phone never asks the Internet (since 0.9.0) |

If the PC receives nothing for 12 seconds, it closes the session and releases anything that was held down.

## Password screen (since 0.9.0)

A normal program cannot touch the password screen, and Orbe does not open until someone signs in. If it is turned on in the PC window, a Windows service opens another Orbe on that screen while the password is being asked for. It uses **the same port and the same identity**: locking or unlocking drops the connection and the phone reconnects as usual.

There, `lock` arrives as `{"on":true,"type":true}` and only `btn`, `ptr`, `key`, `text`, `jump`, `ping`, `signin`, `screen` (`look`, `on` and `off`) and `power` (`screen`, `sleep`, `restart` and `shutdown`) are obeyed. Pairing, file connections and seeing the screen are refused with `locked`; a copy already in progress carries on, and the picture is cut.

The password is only typed if Windows is still asking for it, if its screen is the one being shown and if the cursor is not in a box that is not a password box. It is neither stored nor logged. With the PC unlocked, `signin` types nothing.

To recognize phones before anyone signs in, the service reads `inicio.bin`, in Orbe's data folder: the PC's identity and the SHA-256 of each `secret`, encrypted with DPAPI for that PC. It only exists while this option is on.

## Files (TCP over TLS, since 0.7.0)

They use **another connection** to the same port, so a large copy or a slow drive never keeps a click waiting. The phone opens it when needed and starts with:

```json
{"t":"files","v":1,"id":"<phone>","secret":"<stored key>"}
```

The PC replies `{"t":"files","v":1}` or `denied`. It then serves requests one at a time, and closes the connection after a minute without any. A failure is answered with `{"t":"error","why":…}`: `access`, `missing`, `busy`, `full`, `toobig`, `changed`, `open`, `disk` or `bad`.

| Request | Reply |
|---|---|
| `roots` | `roots`: `places`, the known folders (`k`: `desktop`, `downloads`, `documents`, `pictures`, `videos` or `music`; `path`), and `drives` (`path`, `n`: label, `s`: size, `f`: free; 0 if it did not answer in time) |
| `list`: `path` | One or more `list` with `items`: `n` (name), `d`: 1 for a folder, `s` (size) and `m` (date, in milliseconds). `more`: 1 if another one follows; `cut`: 1 if there were more than 20,000 and some are missing. Unsorted, and without hidden or system items |
| `open`: `path` | `done`. The file opens on the PC with its usual program |
| `get`: `path`, `from` | `file` with `s` (size) and `m` (date), followed by the contents from byte `from` |
| `put`: `path` (folder; empty: Downloads), `name`, `s`, `m` | `go`; the phone sends the contents, and the PC replies `done` with `name`, the name it ended up with. `s` is only used to reserve space (negative: unknown) |

Contents travel in **type 2** messages, each with a piece of up to 64 KB. When sending to the PC, an empty piece means "that's all". To cancel, the connection is closed.

Paths must be complete and belong to a drive or a network folder. Incoming files are written under a temporary name and get their own once complete; they never replace another file: `photo (1).jpg`. There is no command to delete, move or rename anything.

## Seeing the screen (TCP over TLS, since 0.10.0)

It also has **its own connection**, open only while someone is watching. The phone starts with the monitor it wants to see (`d`; empty, the main one) and the largest size it can show:

```json
{"t":"view","v":1,"id":"<phone>","secret":"<stored key>","d":"<monitor>","w":1920,"h":1080}
```

The PC replies `{"t":"view","v":1}` or `denied`. Each phone has only one: opening another closes the previous one. It is also closed when the PC is locked or the phone is removed.

| From the PC | Content |
|---|---|
| `size` (JSON) | A new video starts: `d`, the monitor; `w` and `h`, the video size; `pw` and `ph`, the monitor size in pixels; `hw`, whether the graphics card encodes it. The picture count goes back to zero |
| `wait` (JSON) | Windows does not allow watching right now (an administrator prompt, a resolution change). The PC keeps trying |
| `fail` (JSON) | Not possible: `why`, `unsupported` or `error` |
| Type 3 | A picture: 1 byte (1 if it is complete and does not depend on earlier ones) and H.264 in Annex B format |
| Type 4 | The pointer, which is not drawn in the video: 1 byte (1 if visible) and `x` and `y` (`i32`), the corner of its drawing in monitor pixels. Repeated every 2 seconds even if nothing changes: it is the sign of life |
| Type 5 | The pointer drawing: width and height (`u16`) and its RGBA pixels, with color already multiplied by transparency |

| From the phone | Fields |
|---|---|
| `got` | `n`: pictures received since the last `size`. With 3 unanswered, the PC sends no more: a slow network skips pictures instead of falling behind. If answers are slow, quality drops. Repeated while the screen is still, as a sign of life |
| `show` | `d`: switch to another monitor |
| `whole` | Asks for a complete picture |

If the PC receives nothing for 12 seconds, it closes. Taps on the picture do not travel here but over the command connection, with `at` and `btn`.

## Movement (UDP)

**Accumulated totals** are sent, not steps. If a packet is lost, the next one carries everything that was missing; if one arrives late, it is discarded by its sequence. Clicks carry the same totals, so they never happen before the preceding movement.

| Bytes | Contents |
|---|---|
| 0–3 | `O` `R`, version 1, type 1 |
| 4–11 | Session |
| 12–19 | Sequence. Serves as the nonce (preceded by 4 zero bytes) and always increases |
| 20–35 | Encrypted: `x`, `y`, wheel `x`, wheel `y` (`i32`) |
| 36–51 | AES-256-GCM tag, which also protects the header |

`x` and `y` are in 1/64 of a mouse "count": the PC sends them to Windows as relative movement, so the Windows pointer speed and acceleration apply. On the wheel, 120 is one step. Totals wrap around on overflow.

## Finding a PC whose address changed (UDP)

The phone broadcasts `O R 1 2` + PC id + 8 random bytes. Only that PC replies, with `O R 1 3` + the same + port `u16`. The reply is not trusted on its own: the certificate is then checked as usual.

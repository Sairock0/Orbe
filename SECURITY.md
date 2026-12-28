# Seguridad

**Español** · [English](#security)

## Avisar de un fallo

No abras un Issue público. Usa **[Avisar en privado](https://github.com/Sairock0/Orbe/security/advisories/new)**: solo lo ve quien mantiene Orbe.

Cuenta qué versión usas, qué pasa y cómo repetirlo. Es un proyecto personal: se atiende en cuanto se puede, sin plazo garantizado.

Solo la última versión recibe arreglos.

## De qué protege Orbe

- **Alguien en tu misma red**, sin un teléfono emparejado, no puede dar órdenes, ver la pantalla ni los archivos, ni leer lo que viaja.
- **Un PC que se haga pasar por el tuyo**: el teléfono solo acepta el certificado que venía en el código QR.
- **Un código QR viejo**: vale una sola vez.

Orbe no ejecuta nada que venga de Internet, no tiene servidores y no recoge datos.

## De qué no protege

- **Un teléfono emparejado** maneja el PC como quien está sentado delante, pantalla y archivos incluidos. Empareja solo teléfonos de confianza y quita los que ya no uses desde la ventana del PC.
- **Un programa malicioso que ya funciona en tu PC o en tu teléfono.**
- Orbe está hecho para la red de casa: no abras su puerto en el router.

## Comprobar una descarga

Descarga Orbe solo desde [Releases](https://github.com/Sairock0/Orbe/releases). GitHub muestra ahí la huella SHA-256 de cada archivo.

```powershell
Get-FileHash .\Orbe-Windows-0.8.0.exe
```

La app de Android va siempre firmada con el mismo certificado, y Android rechaza una actualización que no lo lleve. Su huella SHA-256:

```
09:4B:C6:26:83:EF:7C:B8:0F:F9:D9:BE:72:E3:07:57:3C:68:33:6C:86:68:8D:97:F8:5B:CB:9C:76:9F:85:F2
```

---

# Security

[Español](#seguridad) · **English**

## Reporting a vulnerability

Please don't open a public issue. Use **[Report privately](https://github.com/Sairock0/Orbe/security/advisories/new)**: only the maintainer sees it.

Say which version you use, what happens and how to reproduce it. This is a personal project: reports are handled as soon as possible, with no guaranteed deadline.

Only the latest version gets fixes.

## What Orbe protects against

- **Someone on your network** without a paired phone can't send commands, see the screen or files, or read the traffic.
- **A PC pretending to be yours**: the phone only accepts the certificate that came in the QR code.
- **An old QR code**: each one works only once.

Orbe runs nothing that comes from the Internet, has no servers and collects no data.

## What it doesn't protect against

- **A paired phone** controls the PC like someone sitting in front of it, files included. Only pair phones you trust, and remove the ones you no longer use from the PC window.
- **Malware already running on your PC or phone.**
- Orbe is made for a home network: don't open its port on your router.

## Checking a download

Only download Orbe from [Releases](https://github.com/Sairock0/Orbe/releases). GitHub shows the SHA-256 hash of each file there.

```powershell
Get-FileHash .\Orbe-Windows-0.8.0.exe
```

The Android app is always signed with the same certificate, and Android rejects any update without it. Its SHA-256 fingerprint:

```
09:4B:C6:26:83:EF:7C:B8:0F:F9:D9:BE:72:E3:07:57:3C:68:33:6C:86:68:8D:97:F8:5B:CB:9C:76:9F:85:F2
```

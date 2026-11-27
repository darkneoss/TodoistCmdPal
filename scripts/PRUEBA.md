# Probar TodoistCmdPal en una PC con Windows 11

Necesitas **Windows 11 y permisos de administrador**, sin herramientas de desarrollo ni modo desarrollador. Si falta PowerToys, la descarga ocupa aproximadamente 1 GB.

## Qué llevar (una carpeta)

| Archivo | Contenido |
|---|---|
| `TodoistCmdPal.cer` | Certificado público de prueba |
| `TodoistCmdPal_x64.msix` o `TodoistCmdPal_arm64.msix` | Extensión firmada para la arquitectura de la PC |
| `instalar.ps1`, `limpiar.ps1`, `PRUEBA.md` | Kit de esta carpeta |

Los paquetes y el certificado se generan en la máquina de build y no van en git. La clave privada `.pfx` nunca sale de esa máquina.

## Pasos

1. Abre **PowerShell como administrador** con la misma cuenta de Windows que usará la extensión, en la carpeta del kit:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\instalar.ps1
   ```
   Instala PowerToys solo si falta Command Palette, confía en el certificado si hace falta e instala la extensión. Guarda los cambios en `%LOCALAPPDATA%\TodoistCmdPal-test\state.json`; conserva ese archivo hasta limpiar.
2. Abre Command Palette (`Win+Alt+Space`) y ejecuta **Reload**.
3. Abre **Add Todoist task** → ajustes de la extensión → pega el token de https://app.todoist.com/app/settings/integrations/developer.
4. Recorre todo el checklist siguiente y anota cualquier fallo.
5. Al terminar, en PowerShell como administrador con la misma cuenta:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\limpiar.ps1
   ```
   Quita la extensión y sus ajustes. Conserva el certificado si ya estaba confiado o si RaindropCmdPal lo necesita; desinstala PowerToys solo si este kit lo instaló.
6. **Regenera el token** en https://app.todoist.com/app/settings/integrations/developer: estuvo guardado en texto plano en la PC de prueba.

## Checklist

- [ ] Quick Add con "test cmdpal mañana p1 #Inbox" crea la tarea con la fecha y la prioridad.
- [ ] Today lista vencidas y de hoy, con las vencidas arriba.
- [ ] Cada uno de los tres órdenes cambia la lista.
- [ ] Enter abre la tarea y no la completa.
- [ ] Complete la quita y aparece en Todoist como completada.
- [ ] Postpone a mañana y a la próxima semana. En una recurrente, la regla se conserva o la opción no aparece.
- [ ] Un token inválido muestra "Invalid API token".
- [ ] Con el wifi apagado, la paleta muestra un error y la banda "offline", sin que la extensión se cierre.
- [ ] Dock: "Pin to Dock" en "Todoist: Today" o desde los ajustes de la Dock muestra la banda con la siguiente tarea.
- [ ] ✓ en la banda completa la tarea y pasa a la siguiente.
- [ ] Completar en la paleta actualiza la banda.
- [ ] Fijar en la Dock: anclar 'Todoist: Today' muestra la banda (no la página).
- [ ] Abrir una tarea sin la app de escritorio de Todoist abre `https://app.todoist.com/app/task/<id>` en el navegador.
- [ ] El icono propio muestra una marca blanca sobre un cuadrado coral, legible en la paleta y la Dock.

## Si algo falla

- **"Windows 11 is required"**: Command Palette no funciona en Windows 10; prueba en otra PC.
- **Certificado no confiable en Add-AppxPackage**: ejecuta el instalador como administrador y comprueba que el `.cer` corresponde al paquete firmado.
- **Missing file**: coloca el `.cer` y el `.msix` de la arquitectura correcta junto a `instalar.ps1`, o pasa `-Folder` con esa ruta.
- **La extensión no aparece**: ejecuta **Reload** o reinicia Command Palette/PowerToys; comprueba que Command Palette esté habilitado.
- **Invalid API token**: revisa el token en los ajustes y regénéralo si hace falta.
- **Couldn't reach Todoist / offline**: recupera la conexión y reintenta el refresco.
- **El certificado se conserva al limpiar**: es esperado si ya estaba confiado o si RaindropCmdPal sigue instalado; quitar el certificado compartido rompería esa extensión.

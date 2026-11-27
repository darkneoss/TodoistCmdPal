# Notas de la API de Todoist v1

Probado con curl el 2026-11-26 contra `https://api.todoist.com/api/v1`, en una cuenta real y en un proyecto temporal que se borró al terminar.

## Decisiones

- **DECISIÓN `QuickAddEncoding` = `json`.** `POST /tasks/quick` acepta `{"text": "..."}` con `Content-Type: application/json` y responde 200 con el objeto tarea. El body debe ir en UTF-8: el emoji llega bien.
  - Form-urlencoded también funciona, pero no se usa.
- **DECISIÓN `HasDayOrder` = sí, pero casi siempre vale `-1`.** `day_order` y `child_order` vienen en cada tarea de `tasks/filter`. `day_order` es `-1` mientras el usuario no reordene a mano la vista Hoy.
  - "Todoist order" ordena primero las tareas con `day_order >= 0`, ascendente. Después van las de `-1`, por `project_id` (en el orden de `GET /projects`) y luego por `child_order`.
- **DECISIÓN `RecurringPostpone` = `none`.** Un `POST /tasks/{id}` con `{"due_date":"2026-11-28"}` sobre una tarea "every day" la deja con `is_recurring: false` y `string: "2026-11-28"`, o sea que **rompe la recurrencia**. En la v1 las recurrentes no ofrecen "Postpone".
- **DECISIÓN `WebTaskUrl` = `https://app.todoist.com/app/task/{id}`.** No viene en la documentación. Va al checklist de `PRUEBA.md` para confirmarlo.
  - `todoist://` sí está registrado cuando la app de escritorio está instalada (`HKCR\todoist\shell\open\command`, la app de la Store). Se prefiere `todoist://task?id={id}`.
- **DECISIÓN `ProjectsShape` = `{results, next_cursor}`.** `GET /projects?limit=200` pagina igual que las tareas.

## Hallazgos que cambian el código

- **Los ids son cadenas alfanuméricas** (por ejemplo `6aBcD3eFgH4iJkLm`), no números.
- **No hay un campo `due.datetime` aparte.** `due.date` trae una de tres formas:
  - `"2026-11-26"`: todo el día.
  - `"2026-11-27T16:00:00Z"`: hora fija en UTC. `due.timezone` trae la zona, por ejemplo `"America/Mexico_City"`.
  - `"2026-11-27T10:00:00"`: hora flotante, sin `Z`. Esta forma sale de la documentación y no se ha visto en la práctica.
  - El parser tiene que aceptar las tres. La fecha local de la tarea se calcula convirtiendo la hora UTC a la hora local.
- **`due.string` viene en el idioma del usuario** (`"27 nov 10:00 AM"`, `lang: "es"`). Se muestra tal cual.
- **Un proyecto con espacios se escribe con la barra invertida: `#CmdPal\ test`.** Así sí lo asigna. Con `#CmdPal test` la tarea se queda en la Bandeja de entrada y el texto conserva "#CmdPal test". La ayuda de Quick Add lo menciona.
- **`@etiqueta` solo se aplica si la etiqueta ya existe.** Una etiqueta que no existe se queda en el texto y no se crea.
- **La prioridad funciona así:** `p2` llega como `priority: 3`. Se confirma la inversión.
- **`POST /tasks/{id}/close` responde 204.**
- **Un token inválido responde 401** con `{"error_tag":"UNAUTHORIZED", "error_code":477}`.
- **`tasks/filter` con `today | overdue` y `limit=200`** responde `{results, next_cursor}`, con `next_cursor: null` en la última página.

## SDK y Dock (verificado en la máquina de build, 2026-11-26)

- **DECISIÓN: enfoque A.** `Microsoft.CommandPalette.Extensions` 0.11.260520004, la versión que ya está fijada, trae la API de la Dock, así que no hace falta subir de versión.
  - `ICommandProvider3.GetDockBands()` devuelve `ICommandItem[]`.
  - `ICommandProvider4.GetCommandItem(String)` devuelve `ICommandItem`.
- **El Toolkit oficial ya trae lo necesario**:
  - `CommandProvider` expone `public virtual ICommandItem[] GetDockBands()`, que se puede sobrescribir.
  - También trae `WrappedDockItem` y `WrappedDockList`. El toolkit de JPSoftworks no hace falta.
- **El build Debug x64 tiene un solo aviso:** `APPX1707`, porque no hay archivo de implementación para el `.winmd` de CommandPalette. Es inofensivo, porque Raindrop también lo tiene.

### Banda de la Dock: forma usada

- Se usa `WrappedDockItem(IListItem[] items, string id, string displayTitle)`, con id `darkneoss.todoist.nextTask`. Su propiedad `Items` actualiza la lista interna y emite `ItemsChanged`; su `Command` es una `WrappedDockList`, que es interna al Toolkit. No hace falta una página propia. Fuentes: [WrappedDockItem.cs](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/Dock/WrappedDockItem.cs), [WrappedDockList.cs](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/Dock/WrappedDockList.cs).
- La forma sigue [SampleButtonsDockBand.cs](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/ext/SamplePagesExtension/SampleButtonsDockBand.cs): una lista de botones `ListItem(ICommand command)` dentro de la banda. El primer ítem es el cuerpo, con `Title`, `Subtitle` y `Command` cambiados mediante los setters observables de [CommandItem.cs](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/CommandItem.cs); abre la instancia existente de Today, ajustes o refresco según el estado. El título exterior de `WrappedDockItem` es fijo y sirve para identificar la banda; el texto dinámico vive en el primer ítem.
- Los botones usan `ListItem(ICommand command)`, `Title = ""`, `Icon = new IconInfo(glyph)` y comandos con `Name = ""` (`CommandItem.Title` usa el nombre del comando como respaldo). Se recrean los comandos que capturan la tarea. Fuentes: [ListItem.cs](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/ListItem.cs), [Command.cs](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/Command.cs).
- [CommandProvider.cs](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/CommandProvider.cs) expone `GetDockBands()` y `GetCommandItem(string id)` virtuales; se sobrescriben ambos, como en [SamplePagesCommandsProvider.cs](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/ext/SamplePagesExtension/SamplePagesCommandsProvider.cs). El id está en `Command.Id`, no en `CommandItem`: se asigna a la página Today para que fijar el comando superior resuelva a la banda, siguiendo el comentario y la construcción de `_allClocksBandItem` en [TimeDateCommandsProvider.cs](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/ext/Microsoft.CmdPal.Ext.TimeDate/TimeDateCommandsProvider.cs). El retorno de la banda desde `GetCommandItem` sigue el contrato de esta tarea; TimeDate actual separa páginas y bandas para otros escenarios de fijación.
- Fuentes consultadas en `main`; se evita usar las opciones recientes de ancho y presentación del texto de la Dock. Los cambios del store se agrupan en un temporizador de una sola ejecución de 150 ms, con captura de excepciones y liberación al cerrar el provider. La compatibilidad compilada con el paquete fijado queda para la máquina de build: esta PC no tiene SDK de .NET.

## Reprogramar conservando la hora (verificado con curl, 2026-11-26)

- `POST /tasks/{id}` con `{"due_datetime":"2026-11-30T16:00:00Z"}`, sobre una tarea de mañana a las 10:00 en una zona UTC-6, la mueve al lunes 30 a las 10:00 local y **conserva la zona horaria**. `due.string` queda como `"2026-11-30 10:00"`.
- `{"due_date":"2026-11-28"}` la deja como tarea **de todo el día**.
- **DECISIÓN:** al posponer se calcula la fecha destino.
  - Para una tarea con hora se manda `due_datetime`: la misma hora local en la fecha nueva, convertida a UTC.
  - Para una tarea sin hora se manda `due_date`.
  - Ya no se manda `due_string`.

## Ancho del texto en la Dock (verificado en la máquina de build, 2026-11-26)

- **El SDK no ofrece un ajuste tipado.** Ni 0.11.260520004 ni 0.12.260812002 (la más nueva en nuget.org) traen `DockLabelWidth`, `SetDockLabelWidthLimits` ni la cadena `Microsoft.CommandPalette.Dock.MaxLabelWidth`. Esos helpers existen en `main` de PowerToys desde septiembre de 2026, pero todavía no salen en un paquete.
- **Sí hay una vía genérica.** `IExtendedAttributesProvider.GetProperties()`, que devuelve un `IDictionary<string, object>`, existe en 0.11, y el `ListItem` del Toolkit la implementa. `CommandItem` declara un `GetProperties()` virtual.
- **DECISIÓN:** el ítem cuerpo de la banda sobrescribe `GetProperties()` y agrega a mano las claves `Microsoft.CommandPalette.Dock.MaxLabelWidth` y `MinLabelWidth`, con un `double` en DIP, igual que Media Controls.
  - Que el ancho cambie depende de que **la versión de PowerToys del usuario** lea esas claves. Se confirma en la prueba con Windows 11.
- **El atajo sí está en 0.11:** `KeyChordHelpers.FromModifiers(bool ctrl, bool alt, bool shift, bool win, VirtualKey vkey, int scanCode)` y `CommandContextItem.RequestedShortcut` (`KeyChord`).

## Formas del Toolkit usadas en el bloque B

Fuentes anteriores a mayo de 2026, fijadas al commit `87b6ca0ab6bbcf10cb237f61dddff3119d3ad7b9` de PowerToys:

- [`ListItem.Section`](https://github.com/microsoft/PowerToys/blob/87b6ca0ab6bbcf10cb237f61dddff3119d3ad7b9/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/ListItem.cs): propiedad `string`; se usa para Overdue y Today.
- [`Tag.Foreground` y `Tag.Background`](https://github.com/microsoft/PowerToys/blob/87b6ca0ab6bbcf10cb237f61dddff3119d3ad7b9/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/Tag.cs): ambas son `OptionalColor`.
- [`ColorHelpers.FromRgb(byte, byte, byte)` y `FromArgb(byte, byte, byte, byte)`](https://github.com/microsoft/PowerToys/blob/87b6ca0ab6bbcf10cb237f61dddff3119d3ad7b9/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/ColorHelpers.cs): devuelven `OptionalColor`; el primer argumento de FromArgb es el alfa. Se usa alfa 32 para el fondo de las etiquetas.
- [`ToggleSetting(string key, string label, string description, bool defaultValue)`](https://github.com/microsoft/PowerToys/blob/87b6ca0ab6bbcf10cb237f61dddff3119d3ad7b9/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/ToggleSetting.cs): deriva de `Setting<bool>`; se usa para las cuatro opciones de reprogramar.
- [`IconInfo`](https://github.com/microsoft/PowerToys/blob/87b6ca0ab6bbcf10cb237f61dddff3119d3ad7b9/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions.Toolkit/IconInfo.cs) no tiene constructor con color. Se usan PNG de círculos generados por `assets-src/make_icons.py`, para prioridades y los veinte colores de proyecto.
- El cuerpo de la banda sobrescribe `GetProperties()` y mezcla los atributos base con las dos claves de ancho en `double`, según la forma virtual verificada en el paquete 0.11 por la máquina de compilación. El código histórico anterior a mayo todavía muestra ese método sin `virtual`; prevalece la verificación del paquete fijado. **Needs build check:** confirmar la sobrescritura con 0.11.260520004 y probar que el host aplica ambos anchos.

Las otras formas anteriores también requieren su comprobación final de compilación con el paquete fijado; esta PC no tiene SDK de .NET y no se ejecutó build, restore ni instalación.

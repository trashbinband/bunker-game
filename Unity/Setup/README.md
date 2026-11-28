# Подготовка проекта Unity

Сам проект `Unity/BunkerGame` создаётся в Unity Hub на компьютере разработчика. Эта папка — заготовка,
которую скрипт `setup` переносит в проект: editor-скрипты, отладочный скрипт ядра и записи пакетов в `manifest.json`.
Когда проект создан и закоммичен, папку `Unity/Setup` можно удалить: дальше скрипты живут в `Unity/BunkerGame/Assets`.

## 1. Создать проект
Unity Hub → **New project** → редактор **Unity 6 LTS** → шаблон **Universal 3D** →
имя `BunkerGame`, расположение `<репозиторий>/Unity` → **Create project**. Дождаться открытия и закрыть Unity.

## 2. Донастроить
Из корня репозитория:
- Windows: `powershell -ExecutionPolicy Bypass -File Unity/Setup/setup.ps1`
- macOS / Linux: `bash Unity/Setup/setup.sh`

Скрипт копирует в проект:

| Файл | Что делает |
|---|---|
| `Assets/Editor/Bunker/ContentSync.cs` | Зеркалит `Game/Content` → `Assets/StreamingAssets/Content` перед Play и перед сборкой; меню **Bunker → Content → Sync to StreamingAssets** |
| `Assets/Editor/Bunker/CouncilRoomBuilder.cs` | Меню **Bunker → Scene → Build Council Room**: собирает `Assets/Scenes/CouncilRoom.unity` |
| `Assets/Scripts/Debug/MatchDebug.cs` | При старте сцены генерирует партию и печатает в консоль персонажей, итог и эпилог |

и добавляет в `Packages/manifest.json`:
```json
"com.bunker.core": "file:../../../Game/BunkerCore",
"com.bunker.art": "file:../../../Art",
"com.coplaydev.unity-mcp": "https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#v10.3.0",
```
`com.bunker.art` — папка `Art/` как локальный пакет: модели и текстуры не копируются в `Assets`,
сцена ссылается на `Packages/com.bunker.art/Models/*.fbx`. Unity создаст `.meta` в `Game/BunkerCore` и `Art/` — их коммитим.

## 3. Unity MCP (управление редактором из Claude Code)
Нужны git в PATH, Python 3.10+, [uv](https://docs.astral.sh/uv/) (`winget install astral-sh.uv` или `brew install uv`)
и Claude Code CLI (`claude`).
1. Открыть проект. Пакет MCP for Unity подтянется из manifest.json.
2. **Window → MCP for Unity → Toggle MCP Window** (Ctrl+Shift+M).
3. Транспорт **HTTP**, нажать **Start Server** — поднимется локальный сервер `http://127.0.0.1:8080/mcp`.
4. На вкладке **Connect** выбрать **Claude Code** → **Configure** (или **Configure All Detected Clients**).
   То же вручную, из папки репозитория:
   ```bash
   claude mcp add --scope local --transport http UnityMCP http://127.0.0.1:8080/mcp
   ```
5. Перезапустить Claude Code в папке репозитория; `claude mcp list` должен показать `UnityMCP` как connected.
   Проверка: попросить Claude прочитать консоль Unity (`read_console`) и иерархию сцены (`manage_scene`).

## 4. Сцена и проверка ядра
1. **Bunker → Scene → Build Council Room** — откроется `Assets/Scenes/CouncilRoom.unity`:
   стол в центре, 10 стульев спинками от стола, янтарная лампа и холодный заполняющий свет, камера во главе стола.
2. **Play**. В консоли: `[ContentSync] …`, затем `[MatchDebug]` — контент, персонажи, итог и эпилог; ошибок быть не должно.
   Seed меняется в инспекторе объекта `MatchDebug`, перезапуск — контекстное меню компонента → «Сыграть партию».
3. Закоммитить `Unity/BunkerGame` (Assets, Packages, ProjectSettings) и новые `.meta` в `Game/BunkerCore` и `Art/`.
   `git status` не должен показывать `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Assets/StreamingAssets/Content/`.

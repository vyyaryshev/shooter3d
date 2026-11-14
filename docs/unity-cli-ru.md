# Unity CLI в shooter3d

Установлен Unity CLI 1.0.0 и официальный плагин `unity@unity-agent-plugin`
для Codex (пользовательская установка, вступает в силу в следующей сессии).
В проект добавлен `com.unity.pipeline` 1.0.0 для подключения к открытому Editor.
Версия Editor остаётся 6000.2.1f1.

```powershell
unity --version
unity status --project-path D:/vb/Unity/shooter3d --json
unity command --query console --project-path D:/vb/Unity/shooter3d
unity recompile --project-path D:/vb/Unity/shooter3d --timeout 120 --json
```

После первого добавления Pipeline открытый Editor должен импортировать пакет
и завершить компиляцию; обычно для этого достаточно переключиться в его окно.
`STATUS_PIPELINE_LOAD_PENDING` означает, что подключение ещё не поднялось.
Окно прогресса Compiling Scripts нужно дождаться, а не закрывать как обычный диалог.

Для Codex инструкции уже включены в официальный плагин: `unity-cli` и
`unity-pipeline`. Дополнительный MCP-сервер не требуется при доступе к терминалу.
Команды Editor следует сначала находить через `unity command --query`,
затем читать их `--help`. Не использовать выдуманные имена команд.
Установка глобального плагина не хранится в git проекта.

Из-за ранее замеченной потери состояния сцен не запускать Play Mode автоматически.
Подключение CLI само по себе не означает, что эта проблема устранена.

Официальная документация:
- https://docs.unity.com/en-us/unity-cli/use-unity-cli
- https://github.com/Unity-Technologies/unity-agent-plugin

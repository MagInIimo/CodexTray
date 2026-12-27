<p align="center">
  <a href="README.md">English</a> | <b>Русский</b> | <a href="README.es.md">Español</a> | <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

# CodexTray

Лёгкий нативный виджет **мониторинга лимитов и автопродолжения** для **OpenAI Codex Desktop** на **Windows 10 / 11** в стиле Fluent Design.

<p align="center">
  <img src="docs/demo.gif" alt="CodexTray демо" width="480" />
</p>

![Виджет CodexTray (1 строка)](docs/widget_horizontal.png)

![Виджет CodexTray (2 строки)](docs/widget_stacked.png)

![Виджет CodexTray (компактный)](docs/widget_compact.png)

![Панель CodexTray (Русский)](docs/popup_dark.png)

## Возможности

- **Живые лимиты Codex** (читаются напрямую из `~/.codex/sessions`):
  - **5-часовой лимит:** остаток в `%`, цветная полоса, график истории остатка, точное время сброса и обратный отсчёт.
  - **Недельный лимит:** остаток в `%`, прогресс-бар и дата сброса.
- **Умное автопродолжение нескольких чатов:**
  - Выбор **одного или сразу нескольких чатов** галочками (сабагенты и `Guardian review` скрыты).
  - Живой статус каждого чата: *работает*, *ждёт сброса 5ч*, *длинный/недельный лимит*, *завершён*, *остановлен*.
  - После сброса 5-часового окна (плюс настраиваемая пауза) виджет сам открывает нужный чат через `codex://threads/<id>`, проверяет фокус на окне Codex, отправляет сообщение (например, `продолжай`) и проверяет по логу, что новый ход реально запустился.
  - Не вмешивается в работающие чаты, не спамит повторно и ставит паузу при недельном лимите.
  - Запасной режим **CLI queue** (`codex.exe queue --thread <id> --resume`) без мыши.
- **Нативная работа на панели задач Windows 10 / 11:**
  - **3 вида пилюли:** *1 строка*, *2 строки*, *Компактный*.
  - **Позиция:** *Слева внизу* или *У трея* (если запущен `TempTray` — аккуратно встаёт левее, не перекрывая его).
  - Настройка фона (*Прозрачный*, *Лёгкий*, *Тёмный*, *Светлый*, *Свой цвет + прозрачность*).
  - Светлая/тёмная тема Windows, автоскрытие в полноэкранных играх, поддержка DPI и перезапуска `explorer.exe`.
  - Встроены все фиксы кликов и гонок закрытия окна из `TempTray` v1.4.4.
  - Размер ~145 КБ, один `.exe` на `.NET Framework 4.8`, без лишних зависимостей и без прожорливости по памяти (потоковое чтение по 64 КБ).
- **Дополнительно:**
  - **Русский и английский** интерфейс (автовыбор + переключение в шапке `RU / EN` или через ПКМ).
  - **Проверка обновлений на GitHub** (компактная кнопка `↑ vX.Y.Z` в заголовке при выходе новой версии).
  - Окно **♥ Поддержать проект** с быстрым копированием кошельков.
  - **Автозапуск с Windows** (через `HKCU\Run`, синхронизирован с «Параметры → Приложения → Автозагрузка»).

## Установка

1. Скачай **`CodexTray.exe`** из [Releases](https://github.com/MagInIimo/CodexTray/releases/latest).
2. Запусти **`CodexTray.exe`** (права администратора не нужны).
3. Нажми ЛКМ по виджету, отметь нужные чаты и при желании поменяй текст или задержку (поле ввода Codex находится автоматически на любом экране и DPI).

## Сборка из исходников

Нужен только встроенный в Windows `csc.exe` (`.NET Framework 4.x`, 64-bit):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Поддержать проект

Если **CodexTray** оказался полезен, разработку можно поддержать на любой из кошельков ниже:

<details>
<summary><b>Показать адреса кошельков (BTC, ETH, GRAM/TON, SOL, TRC-20)</b></summary>

### Bitcoin (BTC)
```text
bc1qmgm8kumzesyp3uvzs00x2l7dkx37gxncxg6aeq
```
```text
bc1quz3akscxttvq22u3kg60hqcq4d6up99j3r2s2j
```

### Ethereum (ETH)
```text
0xD944B27A340786b107B3190E6A5C6232fE4fdF1D
```
```text
0xfE0A8163Eb49a7d173b3C9C5bC46e28B3A95aF58
```

### GRAM (TON)
```text
UQDz4pObm1jmI5KPgOYDckno1jt5KH4X50wHNiEKCtPIB8iW
```
```text
UQDTC2KAZc65Nm2P_50RQ7AYHvhWAYZ6tjaFlkzUyJ0YIFW-
```
```text
UQCGVX9IpbBsunHZoy0jlcliB4MZd9_8XCiLGa70vJIsxxRk
```

### Solana (SOL)
```text
7ng6DzVquxZdhx4zDfDAM17EwQbH6FEYV8YopbLHUuEz
```
```text
CZvKBoecfKfULZP3Bi7s8B7hdTtxUyQ77qWkBhhJJhHh
```

### Tron (TRC-20)
```text
TDuMsoWon25xuW3RCWiJfFkGNfSap4nHaZ
```
```text
TTcnfCQeyjVe27YAEVwDWAVAtaYjSAssbw
```

</details>

*(Также доступно прямо в приложении: ЛКМ → кнопка **♥** в заголовке.)*

## Другие мои виджеты

- **[TempTray](https://github.com/MagInIimo/TempTray)** — лёгкий нативный виджет температуры CPU и GPU для панели задач Windows 10/11 (Intel, AMD, NVIDIA, Intel Arc).

## Лицензия

- Код: [MIT License](LICENSE) © 2026 MagInIimo.
- Политика безопасности и подписи кода: [`CODE_SIGNING_POLICY.md`](CODE_SIGNING_POLICY.md).

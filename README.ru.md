<p align="center">
  <a href="README.md">English</a> | <b>Русский</b> | <a href="README.es.md">Español</a> | <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

# CodexTray

Лёгкий нативный виджет **мониторинга лимитов и автопродолжения** для **OpenAI Codex Desktop** на **Windows 10 / 11** в стиле Fluent Design.

<p align="center">
  <img src="docs/demo.gif" alt="CodexTray демо" width="420" />
</p>

![Виджет CodexTray (1 строка)](docs/widget_horizontal.png)

![Виджет CodexTray (2 строки)](docs/widget_stacked.png)

![Виджет CodexTray (компактный)](docs/widget_compact.png)

![Панель CodexTray (Русский)](docs/popup_dark.png)

## Возможности

- **Живые лимиты Codex** (читаются напрямую из `~/.codex/sessions`):
  - **5-часовой лимит:** остаток в `%`, цветная полоса, график истории остатка, точное время сброса и обратный отсчёт.
  - **Недельный лимит:** остаток в `%`, прогресс-бар и дата сброса.
  - Корректно сбрасывает 5ч остаток в `0%` при свежем событии `usage_limit_exceeded`.
- **Умное автопродолжение нескольких чатов:**
  - Общий переключатель **`Вкл / Выкл`** в заголовке карточки (и в меню ПКМ): выключает всё автопродолжение, но проценты `5ч / 7д` и график продолжают обновляться.
  - Сканирует **60 последних** файлов логов (под-агенты не вытесняют обычные чаты), скрывает сабагентов и `Guardian review`.
  - Аккуратный список ровно на 3 полные карточки с тонким скроллбаром (с подсветкой при наведении), плавными шрифтами `Ideal`, галочками, живыми статусами и векторной иконкой открытия чата.
  - Безопасная отправка **Enter-first**: работает даже с черновиком и скриншотами в поле ввода, не нажимает кнопку голосового чата, проверяет по логу запуск нового хода, возвращает мышку и сворачивает Codex обратно.
  - Запасной режим **CLI queue** (`codex.exe queue --thread <id> --resume`) без мыши.
- **Нативная работа на панели задач Windows 10 / 11:**
  - **3 вида пилюли:** *1 строка*, *2 строки*, *Компактный* — с подсказкой при наведении аккуратно **над пилюлей**.
  - **Сдвиг от трея и синхронизация с `TempTray`:** настраивается смещение (`GapPx`), а при запущенном [`TempTray`](https://github.com/MagInIimo/TempTray) виджет встаёт вплотную левее по общему протоколу якоря без перекрытий.
  - Настройка фона (*Прозрачный*, *Стекло*, *Тёмный*, *Светлый*, *Свой цвет + прозрачность + тонкая рамка*).
  - Светлая/тёмная тема Windows, мгновенное автоскрытие в полноэкранных играх и видео (с быстрым откликом `Win`/Пуск/Поиск), окно не закрывается при `Win+Shift+S` и скриншотерах, поддержка DPI и перезапуска `explorer.exe`.
  - Один файл ~196 КБ на `.NET Framework 4.8`, без лишних зависимостей и без прожорливости по памяти (потоковое чтение логов).
- **Дополнительно:**
  - **Русский и английский** интерфейс (автовыбор + переключение через **ПКМ → Язык**).
  - **Проверка обновлений на GitHub** (компактная кнопка `↑ Update` в шапке открывает страницу последнего релиза).
  - Окно **♥ Поддержать проект** с быстрым копированием кошельков.
  - **Установка без прав админа и автозапуск:** ставится в `%LOCALAPPDATA%\Programs\CodexTray\`, добавляет ярлык в меню «Пуск», удаление через «Параметры Windows» (`--uninstall`) и автозапуск через `HKCU\Run`.

## Установка

1. Скачай **`CodexTray.exe`** из [Releases](https://github.com/MagInIimo/CodexTray/releases/latest).
2. Запусти **`CodexTray.exe`** (права администратора не нужны; повторный запуск обновляет установленную копию).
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

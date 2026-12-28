> [!NOTE]
> Это перевод сообщества, поэтому он может не всегда отражать самые последние изменения. Актуальная версия всегда доступна в английском [README](README.md).

# <img src="EverythingToolbar/Images/AppIcon.ico" width="24"> EverythingToolbar

<a href="https://ko-fi.com/stephanrwi"><img src="https://img.shields.io/static/v1?label=Buy%20me%20a%20coffee&message=%E2%98%95&logo=Ko-fi&color=%23FF5E5B" height="25" /></a>
<a href="https://paypal.me/rumswinkel"><img src="https://img.shields.io/static/v1?label=Donate&message=%E2%9D%A4&logo=PayPal&color=%23009cde" height="25" /></a>
<a href="https://github.com/srwi/EverythingToolbar/releases/latest"><img src="https://img.shields.io/github/downloads/srwi/EverythingToolbar/total?color=critical" height="25" /></a>
<a href="https://crowdin.com/project/everythingtoolbar"><img src="https://badges.crowdin.net/everythingtoolbar/localized.svg" height="25" /></a>

Мгновенный поиск файлов на панели задач Windows на базе [Everything](https://www.voidtools.com/).

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/demo.gif" alt="EverythingToolbar в действии" width="80%">

## 🌟 Возможности

### Интеграция с панелью задач
EverythingToolbar располагается прямо на панели задач — в виде полноценного поля поиска на Windows 11, в которое можно сразу вводить запрос, либо в виде компактного значка, открывающего окно поиска по щелчку.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/taskbar_modes.png" alt="Поле поиска и значок поиска на панели задач" width="80%">

Выберите нужный вариант во время настройки или переключите его в любой момент в разделе **Настройки** → **Интеграция с панелью задач**. Кроме того, в Windows 10 EverythingToolbar можно встроить как стандартную панель инструментов (deskband).

### Светлая и тёмная темы
EverythingToolbar органично вписывается в интерфейс Windows 10 и 11, автоматически подстраиваясь под системную тему.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/fast.png" alt="Светлая и тёмная темы" width="80%">

### Пользовательские фильтры поиска
В EverythingToolbar уже включены основные фильтры поиска. Опытные пользователи могут синхронизировать собственные фильтры из Everything для полного контроля над выдачей. Для этого включите параметр **Использовать фильтры Everything** в разделе **Фильтры** настроек EverythingToolbar.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/flexible.png" alt="Пользовательские фильтры поиска" width="80%">

### Быстрые параметры поиска
Мгновенно переключайте флаги поиска (учёт регистра, только слова целиком, учёт пути и регулярные выражения), чтобы находить нужные файлы максимально точно.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/on_point.png" alt="Быстрые переключатели" width="80%">

### Действия с файлами на основе регулярных выражений
Создавайте собственные пункты меню **Открыть с помощью...** в разделе **Настройки** → **Свои действия**. Включите параметр **Автоматически применять действия по типу и регулярному выражению**, чтобы команды выполнялись автоматически при совпадении типа файла и регулярного выражения. Оставьте поле регулярного выражения пустым, чтобы действие отображалось только в контекстном меню.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/custom_actions.png" alt="Настройка своих действий" width="80%">

### Совместимость
EverythingToolbar стабильно работает в Windows 10 и Windows 11. В Windows 11 поле поиска встраивается в панель задач без дополнительных утилит, а для полноценной поддержки панели инструментов (deskband) поддерживается интеграция с такими программами, как [ExplorerPatcher](https://github.com/valinet/ExplorerPatcher) и [StartAllBack](https://www.startallback.com/).

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/compatible.png" alt="Скриншот на Windows 10" width="80%">

### Дополнительные возможности

- Мгновенный доступ к EverythingToolbar по настраиваемому глобальному сочетанию клавиш
- Перетаскивание файлов (Drag-and-Drop) прямо из результатов поиска
- Предпросмотр файлов с помощью [QuickLook](https://github.com/QL-Win/QuickLook) или [Seer](http://1218.io/)
- Поддержка именованных [экземпляров Everything](https://www.voidtools.com/support/everything/multiple_instances/#named_instances)

### Сочетания клавиш

| Сочетание клавиш                                                              | Действие                                      |
|-------------------------------------------------------------------------------|-----------------------------------------------|
| <kbd>↑</kbd> / <kbd>↓</kbd>                                                   | Навигация по результатам поиска               |
| <kbd>Ctrl</kbd> + <kbd>↑</kbd> / <kbd>↓</kbd>                                 | Навигация по истории поиска (если включена)   |
| <kbd>Enter</kbd> / <kbd>Щелчок</kbd>                                          | Открыть файл или папку                        |
| <kbd>Ctrl</kbd> + <kbd>Enter</kbd> / <kbd>Щелчок</kbd>                        | Открыть папку с файлом                        |
| <kbd>Shift</kbd> + <kbd>Enter</kbd> / <kbd>Щелчок</kbd>                       | Открыть в Everything                          |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>C</kbd>                             | Копировать полный путь в буфер обмена         |
| <kbd>Alt</kbd> + <kbd>Enter</kbd> / <kbd>Щелчок</kbd>                         | Показать свойства файла                       |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>Enter</kbd> / <kbd>Щелчок</kbd>     | Запуск от имени администратора                |
| <kbd>Shift</kbd> + <kbd>Правый щелчок</kbd>                                   | Открыть системное контекстное меню            |
| (<kbd>Shift</kbd> +) <kbd>Tab</kbd>                                           | Переключение между фильтрами                  |
| <kbd>Ctrl</kbd> + <kbd>0-9</kbd>                                              | Выбрать фильтр по номеру                      |
| <kbd>Пробел</kbd>                                                             | Предпросмотр файла в QuickLook                |
| <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>S</kbd>                                | Перейти в поле поиска (настраивается)         |

## 📦 Установка

### Требования
- Windows 10 или Windows 11
- [.NET Desktop Runtime 8.0](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) или новее
- Установленный и запущенный [Everything](https://www.voidtools.com) версии ≥ 1.4.1
  > **Примечание:** версия Everything Lite не поддерживается

### Установка EverythingToolbar
Выберите один из способов установки:

- **Установщик**: скачайте с [GitHub Releases](https://github.com/srwi/EverythingToolbar/releases)
- **winget**: `winget install srwi.everythingtoolbar.launcher` или `winget install srwi.everythingtoolbar.deskband`

> **Примечание:** официальные установщики Windows подписаны фондом SignPath Foundation. Подробнее см. в [Политике подписи кода (Code signing policy)](CODE_SIGNING.md).

## ⚙️ Настройка

### Launcher
*Рекомендуется для оригинальной Windows 11*

После установки в Windows 11 откроется помощник настройки, который проведёт вас через первичную конфигурацию. Он предлагает два способа доступа к EverythingToolbar с панели задач — выберите тот, который удобнее:

- **Поле поиска на панели задач** *(только Windows 11)*: встраивает поле поиска прямо в панель задач.
- **Значок на панели задач**: закрепляет EverythingToolbar как обычный значок на панели задач, открывающий окно поиска.

Выбор всегда можно изменить позже в разделе **Настройки** → **Интеграция с панелью задач**.

> Если помощник настройки не запустился автоматически, найдите **EverythingToolbar** в меню «Пуск».

> Пользователи Windows 10, которые предпочитают значок поиска (не рекомендуется), могут найти **EverythingToolbar.Launcher.exe**, запустить его вручную и пройти настройку. Поле поиска на панели задач недоступно в Windows 10 — используйте вместо него панель инструментов (deskband).

### Deskband (панель инструментов)
*Рекомендуется для Windows 10 или при использовании [ExplorerPatcher](https://github.com/valinet/ExplorerPatcher) / [StartAllBack](https://www.startallback.com/)*

После установки в Windows 10:
1. Щёлкните правой кнопкой мыши по панели задач и выберите EverythingToolbar в контекстном меню _Панели_
   > Возможно, потребуется открыть контекстное меню дважды, чтобы пункт EverythingToolbar появился в списке
2. Снимите закрепление панели задач, чтобы настроить размер и расположение ([демонстрационное видео](https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/deskband_resizing_demo.gif))

> **Пользователям Windows 11**: помощник настройки запускается автоматически после установки. Чтобы вместо него использовать панель инструментов (deskband; рекомендуется только с ExplorerPatcher или StartAllBack), закройте помощник и завершите фоновый процесс EverythingToolbar через область уведомлений.

Решение проблем и дополнительные инструкции по настройке см. в [FAQ](FAQ.md).

## 🤝 Участие в разработке

Приветствуется любая помощь! Сообщения об ошибках, предложения новых функций и pull request всегда ценятся. Подробные рекомендации, включая сборку из исходного кода, приведены в [CONTRIBUTING.md](CONTRIBUTING.md).

### Как помочь проекту
- Проверьте существующие [обсуждения проблем (issues)](https://github.com/srwi/EverythingToolbar/issues), прежде чем создавать новые
- Помогайте с открытыми вопросами и обсуждениями
- [Переводите EverythingToolbar](https://crowdin.com/project/everythingtoolbar) на свой язык

## 💖 Поддержка

Если вам нравится EverythingToolbar, автор будет искренне благодарен за поддержку!
Вы можете поддержать проект, поставив звезду на GitHub или сделав пожертвование:

- **[Купить кофе (Ko-fi)](https://ko-fi.com/stephanrwi)**
- **[Сделать пожертвование через PayPal](https://paypal.me/rumswinkel)**

## ❓ Частые вопросы (FAQ)

Ответы на часто задаваемые вопросы, руководства по устранению неполадок и подробные инструкции по настройке доступны на странице [FAQ](https://github.com/srwi/EverythingToolbar/blob/develop/FAQ.md).

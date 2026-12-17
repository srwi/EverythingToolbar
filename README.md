_Read in other languages: [English](README.md), [中文](README.zh-CN.md)_

# <img src="EverythingToolbar/Images/AppIcon.ico" width="24"> EverythingToolbar

<a href="https://ko-fi.com/stephanrwi"><img src="https://img.shields.io/static/v1?label=Buy%20me%20a%20coffee&message=%E2%98%95&logo=Ko-fi&color=%23FF5E5B" height="25" /></a>
<a href="https://paypal.me/rumswinkel"><img src="https://img.shields.io/static/v1?label=Donate&message=%E2%9D%A4&logo=PayPal&color=%23009cde" height="25" /></a>
<a href="https://github.com/srwi/EverythingToolbar/releases/latest"><img src="https://img.shields.io/github/downloads/srwi/EverythingToolbar/total?color=critical" height="25" /></a>
<a href="https://crowdin.com/project/everythingtoolbar"><img src="https://badges.crowdin.net/everythingtoolbar/localized.svg" height="25" /></a>

Instant file search integration for the Windows taskbar powered by [Everything](https://www.voidtools.com/).

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/demo.gif" alt="EverythingToolbar in action" width="80%">

## 🌟 Features

### Taskbar Integration
EverythingToolbar sits right on your taskbar, either as a real search box you can type into directly on Windows 11, or as a compact icon that opens the search window when clicked.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/taskbar_modes.png" alt="Taskbar search box and search icon" width="80%">

Choose either during setup or switch anytime under **Settings** → **Taskbar integration**. Additionally, on Windows 10 EverythingToolbar can be integrated as a native deskband.

### Light & Dark Themes
EverythingToolbar seamlessly blends into Windows 10 and 11, automatically adjusting to your system theme.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/fast.png" alt="Light and dark themes" width="80%">

### Apps and Windows settings
Enable **Settings → Filters → Apps & settings** to search Start menu shortcuts, packaged apps and Windows settings in a separate tab. Type an app name or a keyword such as `volume` and press Enter to open the selected result. This tab works even when Everything is closed. To search only for apps, clear **Show Windows settings** in the gear menu or right-click the search box and clear the same option.

In either table view, Apps & settings shows **Name** and **Type** by default. Right-click a column header to choose columns. Everything and Apps & settings remember their column selections separately.

### Custom Search Filters
EverythingToolbar includes common search filters out of the box. For advanced users, it can synchronize with Everything's custom filters, giving you complete control over your search experience. Enable this feature by checking **Use Everything filters** in the EverythingToolbar's **Filters** settings.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/flexible.png" alt="Custom search filters" width="80%">

### Quick Search Options
Easily toggle search flags (match case, whole word, match path, and regex) to find your files with precision.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/on_point.png" alt="Quick toggles" width="80%">

### RegEx-Powered File Actions
Create custom **Open with** actions by navigating to **Settings** → **Custom actions**. Enable **Automatically apply rules based on condition** to execute commands automatically based on file type and regular expressions. Leave the regex field empty to display the action only in the context menu.

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/custom_actions.png" alt="Custom action options" width="80%">

### Compatibility
EverythingToolbar works seamlessly on Windows 10 and Windows 11. On Windows 11 the taskbar search box embeds into the taskbar out of the box, and for full deskband support it integrates with tools like [ExplorerPatcher](https://github.com/valinet/ExplorerPatcher) and [StartAllBack](https://www.startallback.com/).

<img src="https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/compatible.png" alt="Windows 10 screenshot" width="80%">

### Additional Features

- Access EverythingToolbar instantly via customizable global shortcut
- Drag and drop files directly from search results
- Preview files with [QuickLook](https://github.com/QL-Win/QuickLook) or [Seer](http://1218.io/) integration
- Support for custom Everything [instance names](https://www.voidtools.com/support/everything/multiple_instances/#named_instances)

### Keyboard Shortcuts

| Shortcut                                                                 | Function                                 |
|--------------------------------------------------------------------------|------------------------------------------|
| <kbd>↑</kbd> / <kbd>↓</kbd>                                              | Navigate search results                  |
| <kbd>Ctrl</kbd> + <kbd>↑</kbd> / <kbd>↓</kbd>                            | Navigate search history (if enabled)     |
| <kbd>Enter</kbd> / <kbd>Click</kbd>                                      | Open file or folder                      |
| <kbd>Ctrl</kbd> + <kbd>Enter</kbd> / <kbd>Click</kbd>                    | Open containing folder                   |
| <kbd>Shift</kbd> + <kbd>Enter</kbd> / <kbd>Click</kbd>                   | Open in Everything                       |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>C</kbd>                        | Copy full path to clipboard              |
| <kbd>Alt</kbd> + <kbd>Enter</kbd> / <kbd>Click</kbd>                     | Show file properties                     |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>Enter</kbd> / <kbd>Click</kbd> | Run as administrator                     |
| <kbd>Shift</kbd> + <kbd>Right Click</kbd>                                | Open system context menu                 |
| (<kbd>Shift</kbd> +) <kbd>Tab</kbd>                                      | Cycle through filters                    |
| <kbd>Ctrl</kbd> + <kbd>0-9</kbd>                                         | Select filter by number                  |
| <kbd>Space</kbd>                                                         | Preview file in QuickLook                |
| <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>S</kbd>                           | Focus search box (customizable)          |

## 📦 Installation

### Prerequisites
- Windows 10 or Windows 11
- [.NET Desktop Runtime 8.0](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) or later
- [Everything](https://www.voidtools.com) ≥ 1.4.1 installed and running
  > **Note:** The Lite version of Everything is not supported

### Install EverythingToolbar
Choose one of the following installation methods:

- **Installer**: Download from [GitHub Releases](https://github.com/srwi/EverythingToolbar/releases)
- **winget**: `winget install srwi.everythingtoolbar.launcher` or `winget install srwi.everythingtoolbar.deskband`

> **Note:** Official Windows installers are signed by the SignPath Foundation. See the [Code signing policy](CODE_SIGNING.md) for details.

## ⚙️ Setup

### Launcher
*Recommended for unmodified Windows 11 installations*

After installation on Windows 11, the setup assistant will guide you through the configuration process. It offers two ways to reach EverythingToolbar from the taskbar — pick whichever you prefer:

- **Taskbar search box** *(Windows 11 only)*: embeds a search box into the taskbar itself.
- **Taskbar icon**: pins EverythingToolbar as a regular taskbar icon that opens the search window.

Both can be changed later under **Settings** → **Taskbar integration**.

> If the setup assistant doesn't start automatically, search for **EverythingToolbar** in the Windows Start menu.

> For Windows 10 users who prefer the search icon (not recommended), search for **EverythingToolbar.Launcher.exe**, start it manually and follow the setup process. The taskbar search box is not available on Windows 10 — use the deskband instead.

### Deskband
*Recommended for Windows 10 or when using [ExplorerPatcher](https://github.com/valinet/ExplorerPatcher) / [StartAllBack](https://www.startallback.com/)*

After installation on Windows 10:
1. Right-click the taskbar and select EverythingToolbar from the _Toolbars_ context menu
   > You may need to open the context menu twice for EverythingToolbar to appear
2. Unlock the taskbar to adjust size and position ([demonstration video](https://raw.githubusercontent.com/srwi/EverythingToolbar/develop/.github/images/deskband_resizing_demo.gif))

> **Windows 11 users**: The setup assistant starts automatically after installation. To use the deskband instead (only recommended with ExplorerPatcher/StartAllBack), close the assistant and end EverythingToolbar's background process via the system tray.

For troubleshooting and additional setup help, see the [FAQ](FAQ.md).

## 🤝 Contributing

All types of contributions are welcome! Whether you're reporting bugs, requesting features, or submitting pull requests, your help is appreciated. For detailed guidelines, including how to build from source, see [CONTRIBUTING.md](CONTRIBUTING.md).

### How to Contribute
- Check existing [issues](https://github.com/srwi/EverythingToolbar/issues) before creating new ones
- Help with open issues and discussions
- [Translate EverythingToolbar](https://crowdin.com/project/everythingtoolbar) into your language

## 💖 Support

If you're enjoying EverythingToolbar, I'd be truly grateful for your support!
You can show your appreciation by giving a star on GitHub or making a donation:

- **[Buy me a coffee](https://ko-fi.com/stephanrwi)**
- **[Donate via PayPal](https://paypal.me/rumswinkel)**

## ❓ FAQ

For frequently asked questions, troubleshooting guides, and detailed configuration instructions, visit the [FAQ](https://github.com/srwi/EverythingToolbar/blob/develop/FAQ.md).

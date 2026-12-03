<p align="center">
  <img src="docs/logo.png" width="96" height="96" alt="ClipLine Logo" />
</p>

<h1 align="center">ClipLine</h1>

<p align="center">
  <strong>把截图、便签和链接挂在屏幕顶部的 Windows 透明晾衣绳</strong><br/>
  A floating, frameless desktop clothesline for screenshots, notes and links on Windows.
</p>

<p align="center">
  <a href="https://github.com/aluluvip/ClipLine/releases/tag/v0.0.1"><img src="https://img.shields.io/badge/release-v0.0.1-0f766e.svg" alt="Release v0.0.1" /></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078d4.svg" alt="Windows 10 / 11" />
  <img src="https://img.shields.io/badge/license-MIT-green.svg" alt="MIT License" />
</p>

---

> **特别致谢 / Special Thanks**  
> 本项目的交互灵感与核心理念参考自优秀的 macOS 开源项目 **[Tendedero](https://github.com/alejandrobujan/tendedero)**（作者：[Alejandro Buján](https://github.com/alejandrobujan)，MIT 协议）。  
> 为严格遵循原项目的 MIT 授权及 *Name & Icon* 条款，**ClipLine** 是面向 Windows 的独立从零编写的 C#/WPF 实现，使用全新的独立名称、原创图标与演示素材，与原项目无官方隶属或背书关系。

![ClipLine 在浅色桌面上的透明晾衣绳效果](docs/line.png)

![ClipLine 在深色桌面上的透明晾衣绳效果](docs/line-dark.png)

## ✨ 特性亮点

- **极简透明无背景板**：下拉只展示一根细腻的抛物线晾衣绳与悬挂卡片，空白处完全透明且鼠标穿透，不遮挡浏览器标签栏。
- **真实物理晃动**：以晾衣夹咬合处为支点，内置 60 fps 欠阻尼钟摆物理——展开、新卡片落入、微风拂过、鼠标划过、单击复制和横向滚动都会带来自然灵动的摆动。
- **零卡顿剪贴板接管**：支持微信 `Alt+A`、QQ、Snipaste、Win11 截图工具（`Win+Shift+S`）的 `PNG` / `CF_DIB` / `CF_DIBV5` / `FileDrop` 图片、文本便签与链接自动上绳；单击卡片通过后台独立 STA 线程零延迟写回剪贴板，且不抢占当前聊天/编辑器焦点，点完直接 `Ctrl+V` 粘贴。
- **原生 Win11 风格线性系统托盘 + 顶部居中菜单**：系统托盘图标采用自动适配深/浅色任务栏的极简线性图标，与系统音量/网络图标风格一致；晾衣绳顶部正中配有磨砂「菜单」胶囊按钮（远离全屏窗口右上角关闭按钮，防误触），也支持 `Ctrl+Alt+M` 呼出。
- **实用功能完备**：支持「一直挂着」勾选、`一键取下`（支持 `Ctrl+Alt+Z` 整批撤销）、`悬挂数量`上限（不限可滚动 / 25 / 50 / 100）、卡片尺寸、多文件夹截图监视、8 种界面语言实时切换。
- **单文件极轻量**：仅 ~150 KB 单个 `ClipLine.exe`，无需安装、无需下载 .NET 运行时，Windows 10 / 11 开箱即用。

## 📥 下载与使用

前往 **[Releases (v0.0.1)](https://github.com/aluluvip/ClipLine/releases/tag/v0.0.1)** 下载 `ClipLine-v0.0.1-win.zip`（或直接下载 `ClipLine.exe`），解压到任意常规目录（如桌面或 `D:\Tools\ClipLine\`）双击运行即可。

![首次启动询问弹窗](docs/first-run.png)

首次启动会询问一次「复制的东西也挂上来？」，点击 **开启** 即可同时接管截图图片、文字便签与链接（密码框等受保护剪贴板内容绝不记录）。

## ⌨️ 常用操作

| 操作 | 效果 |
| --- | --- |
| 鼠标移至屏幕顶部中间 | 晾衣绳自动滑下；移开后自动收起 |
| `Ctrl+Alt+T` / 菜单「一直挂着」 | 勾选保持常驻显示，再次触发收起 |
| `Ctrl+Alt+F` | 展开并进入搜索框 |
| `Ctrl+Alt+Z` | 撤销取下（支持恢复刚才「一键取下」的全部内容） |
| `Ctrl+Alt+M` / 顶部居中「菜单」按钮 / 右键托盘 | 打开完整功能菜单 |
| 单击卡片 | 立刻放回剪贴板（不抢焦点，直接 `Ctrl+V` 粘贴） |
| 双击卡片 | 打开图片 / 浏览器打开链接 / 编辑便签 |
| 右键卡片 | 复制、打开、编辑便签、另存为、在文件夹中显示、钉住、取下 |
| 拖出 / 拖入 | 将卡片拖到任意应用，或把图片/文字拖到绳子上挂起 |
| `Shift` / `Ctrl` 点、`Ctrl+A`、`Delete` | 连选、多选、全选、批量取下 |
| `←` `→` / 鼠标滚轮 | 挂件超过一屏时直接横向滚动（悬停即可生效，无需先点焦点） |
| `Esc` | 关闭搜索框或收起晾衣绳 |

## 🌐 支持的语言

菜单中点击 **语言 / Language** 即可即时切换，无需重启：
- 跟随系统（默认）
- 简体中文 / 繁體中文 / English / 日本語 / 한국어 / Español / Français / Deutsch

## 📁 数据存储与便携模式

默认保存在 `%LOCALAPPDATA%\ClipLine\`（含 `settings.ini`、`line.json`、`images\`、`trash\`）：
- 取下的剪贴板截图会先移至 `trash\` 保留 7 天，便于 `Ctrl+Alt+Z` 找回；你自己截图目录里的原图永远不会被改动。
- 在 `ClipLine.exe` 同目录新建一个空文件 `ClipLine.portable`，所有数据会改为保存在同目录的 `data\` 文件夹中，方便 U 盘随身携带。

## 🛠️ 从源码编译

无需安装 Visual Studio 或 .NET SDK，直接使用 Windows 自带的 .NET Framework 4.8 编译器即可一键编译：

```bat
build.cmd
```

输出文件位于 `build\ClipLine.exe`。

---

## English Summary

**ClipLine** is a lightweight (~150 KB, single-file, zero-dependency) floating desktop clothesline for Windows 10/11 written from scratch in C# / WPF, inspired by **[alejandrobujan/tendedero](https://github.com/alejandrobujan/tendedero)**.

- **Frameless transparent wire**: No backdrop board — just a subtle curved wire and hanging cards; transparent areas are click-through.
- **60 fps pendulum sway physics**: Cards drop in with spring physics, sway gently in a periodic breeze, and react to hover brush, click, and scroll.
- **Non-activating click-to-copy**: Click any hung photo, note, or link to put it back on the clipboard on a dedicated background STA thread (zero UI stutter, never steals focus from your active app).
- **Rich tray menu**: Keep it down (`Ctrl+Alt+T`), Clear the line (with batch undo via `Ctrl+Alt+Z`), Search (`Ctrl+Alt+F`), Hang limit, Card size, Multi-folder screenshot watching, and 8 built-in languages.
- **Zero-install build**: Run `build.cmd` using the built-in Windows `csc.exe` (`.NET Framework 4.8`).

## 📄 License & Acknowledgements

Released under the **MIT License** — see [LICENSE](LICENSE).

Special thanks to **[Alejandro Buján](https://github.com/alejandrobujan)** for creating **[Tendedero](https://github.com/alejandrobujan/tendedero)** and sharing it under the MIT License. ClipLine is an independent Windows implementation with its own name, original icon, and original screenshots, respecting Tendedero's MIT License and Name & Icon terms.

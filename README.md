# MusicBell 点歌铃

给班级大屏用的**定时自动点歌**小工具：平时静默待在托盘，到点自己把网易云音乐叫到前台、搜索、播放，顺便告诉你「这一节放的是什么」。也能不打开网易云、用内置播放器直接放，带封面和滚动歌词。

![](docs/images/calendar.png)

## 它能做什么

- **日历式点歌**：点某一天 → 输入歌名（自动用网易云 API 联想，带封面）→ 选时间 → 存进当天日程。
- **到点自动放**：到时间点自动呼出网易云、键入搜索词、双击第一首播放，可选打开歌曲详情页。
- **排歌管理**：只放一次 / 每天 / 每周固定星期的重复规则，启用停用、一键试听、删除；同一分钟撞车会自动提示并可顺延。
- **点歌人统计**：每条排歌可填点歌人，支持导入 Excel/CSV 名单，按人统计点了多少首、点了什么、什么时候点的。若想让谁点歌都必须留名，可在「设置 → 常规」勾上「点歌时强制填写点歌人」。
- **内置播放器**：设置里可以选「自动选择 / 内置播放器 / 网易云客户端」。内置播放器带封面、进度、音量与逐句滚动的歌词；会员曲拿不到直链时自动回落去开网易云客户端。
- **两个搜索源**：搜索框上方切「网易云 / B 站」。B 站视频在**软件内置的播放器**里放，不动你的浏览器，默认是 1024×640 的小窗（拖大、F11 全屏都行，全屏时退出 / 还原 / 关闭按钮在**底部工具条**上，一直亮着不自动隐藏）；Cookie 按「B 站客户端 → 浏览器 → 在内置窗口里登录一次」的顺序自动取，没登录时还会自动按掉 B 站的登录弹窗，并会在视频被自动暂停时自动恢复播放。
- **本地音频 / 视频也能排**：日历搜索框下方的「本地」按钮可以直接选一个本地文件。音频（mp3 / wav / m4a / flac 等）走内置播放器；视频（mp4 / mov / wmv / mkv 等）开一个独立小窗播放，支持暂停、重播、全屏，点右上角 X 默认最小化继续放，放完同样按「播完自动关闭」收尾（视频解码依赖系统的 Media Foundation，常见 mp4 / wmv 最稳）。
- **点歌日期上限**：设置 → 常规里的「可点歌的最大天数」默认 7 天，日历里超过「今天 + N 天」的日期自动变灰、点不了；这个上限每天都会跟着今天往后滚（今天能点到 7 天后，明天就能点到 8 天后）。填 0 表示不限制。
- **点歌流程可编辑**：把「点搜索框 → 粘贴歌名 → 回车 → 双击第一首 → 开详情页」拆成步骤卡片，每一步的位置都能点「拾取」在屏幕上直接点一下录下来，存成相对窗口的比例，换分辨率、换 DPI 都不会偏。
- **播完自动关闭**：内置播放器、网易云客户端、B 站视频放完之后，默认再等 5 秒自动收尾（B 站视频会自动读页面里的真实时长），等待秒数在设置里能改；客户端模式也会先查一次歌曲时长再等。
- **课程感知**：读取 ClassIsland 的课程表（单双周、作息时间表），左下角显示当前/下节课、倒计时与进度。可设置「上课不点歌」，以及「上课前自动停掉正在放的东西」——停掉内置播放器、关掉网易云整个客户端、关掉内置的 B 站播放窗，提前量按秒填（0 = 正好打铃那一刻）。而且默认只关「本软件自己叫起来的」那些，你自己开的窗口不动。
- **统计页**：排歌总数、累计播放、点歌排行（前 8 名横条）、24 小时排歌时段分布、重复方式占比、最近 10 条播放记录。

![](docs/images/player.png)
![](docs/images/stats.png)
- **ClassIsland 联动**：附带官方插件，六个行动 —— 放一首歌、放下一首排歌、播放/暂停、停止播放、打开网易云、关闭网易云。软件内的时间点和 ClassIsland 的行动两条路可以同时用。
- **深色/浅色主题**、窗口圆角、会跟着主题走的自绘界面；进度条与音量条是渐变填充的圆角滑杆，右下角提示气泡可以一键关掉。**设置页可加密码保护**（在「设置 → 配置与数据」里设置，PBKDF2 加盐哈希保存）。
- **开机自启**（写注册表 Run 项，被系统「启动应用」禁用、被安全软件拦住或 exe 换了位置时会自动改走启动文件夹快捷方式，并在设置页显示到底是哪种方式生效）、**点右上角 X 默认最小化继续播放**（设置里可改成直接停止）、**单实例**、**检测 GitHub 更新**（只提示，不自动装）。
- 配置与排歌全部是 JSON，**数据目录可以搬到任意位置**（U 盘也行）；提供 `protocol` 协议与命令行入口，方便别的程序调它。

![](docs/images/schedules.png)

## 下载与安装

到 [Releases](https://github.com/ChenyangLT/MusicBell/releases) 下载：

| 文件 | 说明 |
| --- | --- |
| `MusicBell-Setup-x.y.z.exe` | 安装包：开始菜单 + 可选桌面快捷方式 + 可选开机自启 |
| `MusicBell-x.y.z-win-x64.zip` | 便携版：解压即用，内置 .NET 运行时，不挑电脑 |
| `MusicBell.ClassIsland.cipx` | ClassIsland 插件包（也可以从软件「设置 → 联动」里一键释放） |

> 便携版解压后直接双击 `MusicBell.exe`。第一次运行会在 `%AppData%\MusicBell` 建配置，可在「设置 → 配置与数据」里搬走。

## 快速上手

1. 打开网易云音乐并登录一次（播放走的是你本机的客户端，会员曲、日推、歌单都不受影响）。
2. 打开 MusicBell → 「日历点歌」→ 选日期 → 在右下搜索框里打歌名 → 回车/点联想项。
3. 在弹窗里确认时间（可点时间胶囊）、写个「排歌名称」（比如「早读铃」）、要不要重复 → 「保存并排上」。
4. 到点前把网易云放着不管就行，剩下的它来做。

详细图文说明见 [docs/使用说明.md](docs/使用说明.md)。

![](docs/images/people.png)

## ClassIsland 联动

软件里集成了 ClassIsland 插件，两种用法可同时开：

- **软件自己排时间**：在 MusicBell 里排歌，软件负责到点播放（和 ClassIsland 是否运行无关）。
- **ClassIsland 触发**：「设置 → 联动」点「释放插件」→ 把 `.cipx` 装进 ClassIsland（或把文件夹丢进 `ClassIsland\data\Plugins\`）→ 在「自动化 → 行动」的「音乐铃」分组里挑：放一首歌 / 放下一首排歌 / 播放·暂停 / 停止播放 / 打开网易云 / 关闭网易云。插件源码在 [MusicBell.ClassIsland](https://github.com/ChenyangLT/MusicBell.ClassIsland)。

看到 ClassIsland 提示「该插件需要 2.1.x」是正常的：插件用的正是 2.1 的 API。

细节见 [docs/ClassIsland联动.md](docs/ClassIsland联动.md)。

## 数据与配置

默认目录 `%AppData%\MusicBell`：

| 文件 | 内容 |
| --- | --- |
| `config.json` | 所有设置（自启、静默、主题、网易云路径、点击位置、开关、数据目录指针等） |
| `songs.json` | 排歌列表 |
| `people.json` | 点歌人名单 |
| `playlog.json` | 播放记录（统计页与「最近播放」用） |
| `bili-webview\` | 内置 B 站播放器的登录状态（WebView2 数据） |
| `author.json` / `author.jpg` | 关于页作者信息的缓存 |
| `covers\*.jpg` | 封面缓存 |
| `logs\app-*.log` | 运行日志 |

目录指针存在 `%AppData%\MusicBell\location.json`，所以搬到别处也不丢。

## 命令行与协议

~~~text
MusicBell.exe --silent                 # 静默启动（只驻留托盘）
MusicBell.exe --play "周杰伦 晴天"      # 立刻放一首
MusicBell.exe --play-next              # 放「下一个排歌」
MusicBell.exe --pause                  # 播放 / 暂停
MusicBell.exe --stop                   # 停止播放
MusicBell.exe --close                  # 关掉网易云
MusicBell.exe --open-native            # 打开网易云
~~~

对应的协议（ClassIsland 插件用的就是这些，别的程序也能调）：

| 协议 | 作用 |
| --- | --- |
| `musicbell://play?q=歌名&id=网易云ID&label=显示名&src=来源` | 放一首歌（带 `id` 时内置播放器可以直接放） |
| `musicbell://next?src=classisland` | 放「下一个排歌」 |
| `musicbell://pause` / `musicbell://stop` | 暂停 / 停止内置播放器 |
| `musicbell://close` | 关掉网易云客户端 |
| `musicbell://open` | 打开网易云客户端 |

## 从源码构建

需要 .NET 8 SDK、Windows。

~~~powershell
# 便携版 + 插件（输出到 dist\MusicBell，另出 zip）
powershell -ExecutionPolicy Bypass -File tools\build.ps1

# 只出目录、不打包 zip、不编安装包
powershell -ExecutionPolicy Bypass -File tools\build.ps1 -NoZip -NoInstaller

# 依赖系统 .NET 8 桌面运行时的瘦身版
powershell -ExecutionPolicy Bypass -File tools\build.ps1 -FrameworkDependent
~~~

安装包需要 [Inno Setup 6](https://jrsoftware.org/isdl.php)（脚本在 `tools\installer.iss`）。

工程结构：

~~~text
src/MusicBell.App           WPF 主程序（界面、托盘、调度）
src/MusicBell.Core          配置存储、网易云自动化、课表解析、更新检测等
src/MusicBell.ClassIsland   ClassIsland 插件（行动）
tools/                      打包脚本、图标生成、测试工具
docs/                       使用说明、联动文档、截图
~~~

## 已知限制

- 客户端自动化是按窗口比例「点搜索框 + 粘贴 + 双击第一首」实现的。默认流程够用；网易云大改版后可以在「设置 → 播放与点歌方式 → 编辑流程」里重新拾取每一步的位置。
- 内置播放器靠网易云的直链接口，会员专属曲、部分版权曲拿不到直链，这时会自动回落到打开网易云客户端。
- 歌词取自网易云（原文/翻译/逐字注解都能解析）；少数歌只有纯文本歌词，这时会整段铺开、不跟时间走；网易云上完全没有歌词的会直接提示。
- B 站视频在软件自己的 WebView2 窗口里放（依赖系统 WebView2 运行时，Win10/11 一般自带）。这个窗口只负责放视频，登录状态存在数据目录的 `bili-webview` 里；Cookie 提取不到时（浏览器开了应用绑定加密）需要在内置窗口里登录一次。
- 只做了 Windows x64。

## 关于

作者：**Chen_yang_LT** · [GitHub](https://github.com/ChenyangLT) · [B 站](https://space.bilibili.com/3461567773411503)

插件：[MusicBell.ClassIsland](https://github.com/ChenyangLT/MusicBell.ClassIsland)

## 许可

[MIT](LICENSE)
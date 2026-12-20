# 实现与验收记录

## 选型和实现

- 采用 C# 5、.NET Framework 4.8 WinForms、Win32、COM 后期绑定。与 VSTO 相比无需在 Office 中注册加载项，可以独立运行。与纯窗口标题检测相比，PowerPoint 对象模型能区分不同目录的同名文件。WinForms 可以直接控制窗口样式，复用系统运行库。未使用 Office PIA、VBA、网络请求或外部服务。
- src/PowerPoint.cs 在独立 STA 线程约每 450 ms 读取一次已有 PowerPoint 实例，优先通过 ROT 访问，辅以原生对象模型入口。依据 [SlideShowWindows](https://learn.microsoft.com/office/vba/api/powerpoint.application.slideshowwindows) 和 [SlideShowWindow.Presentation](https://learn.microsoft.com/office/vba/api/powerpoint.slideshowwindow.presentation) 定位文件，编辑阶段用 [ActivePresentation](https://learn.microsoft.com/office/vba/api/powerpoint.application.activepresentation)。不主动创建 Office 实例。Office 忙碌时独立采用 Windows 的窗口信息。一次只跟踪一个可连接的 PowerPoint 应用实例。多场放映优先前台窗口，再取活动文稿或上次焦点。非当前文件独立保留计时，只有当前一轮触发声音。
- src/Model.cs 处理每个文件的进入、离开、手动暂停、自动暂停、待选择、结束锁定和归零提醒。保留最多 16 个非当前、非放映 PPT 会话及当前会话。记录已用毫秒与计时锚点，运行时使用 Stopwatch，不按刷新次数扣秒。跨进程恢复依赖 UTC 时间，手动改系统时间会影响重启恢复。状态变化时写文件，放映中约每 10 秒另存检查点，临时文件替换并保留上版。若程序离线时放映消失，使用最后检查点估计退出时刻。离线期间退出又进入无法精确还原。
- src/Program.cs 使用用户登录会话内的命名互斥体、托盘、计时调度和屏幕选择。src/Overlay.cs 使用 WS_EX_NOACTIVATE、WM_MOUSEACTIVATE、SWP_NOACTIVATE 和置顶窗口，不安装键盘钩子。约每 100 ms 刷新，按 [PerMonitorV2](https://learn.microsoft.com/dotnet/desktop/winforms/high-dpi-support-in-windows-forms) 和屏幕工作区换算位置。按窗口句柄定位，必要时按 screenClass 或坐标估算。src/Preferences.cs 管理本地设置，登录启动使用当前用户 Run 键。

## 1.3.0 静默避让与分层绘制

- Placement.cs 在原有空位搜索范围内按 4 像素网格合并重叠区域，用前缀和估计候选位置被文字覆盖的比例。找不到完整空位时选覆盖最少的位置，接近时优先短距离。若仍有遮挡且改善小于 8 个百分点，留在原处。检测到遮挡先淡显，连续两次确认才移位，回位需要连续三次空白。每次自动切换后至少保持 2.4 秒。可关闭自动回位。
- LocalEdges.cs 用当前计时器的预乘颜色和每像素 alpha 估算其下方的可见亮度，分块保存亮度总和与平方和。Appearance.cs 按亮度和标准差选择底板、数字不透明度，加入不同进出阈值以减少背景轻微波动带来的切换。复杂图片、动画和视频仍可能被识别为密集内容。关闭本地检测后，Office 可读的文字边界仍参与选位。
- Overlay.cs 生成文字遮罩。LayerWindow.cs 通过 UpdateLayeredWindow 一次提交新位置和预乘 BGRA 像素。无位置插值，新位置淡入默认约 300 毫秒，可关闭。每次提交释放 DIB 与内存 DC。若系统拒绝分层绘制，重建窗口句柄并回退为整体透明度。保留 1.2 的 XML 字段，首次运行转换自定义参数。
- Debian 13 / Mono 自动测试 133 项通过。新增最小遮挡、重叠合并、微小收益不移位、冷却、回位开关、淡入、提示优先级、各背景分层参数、预乘像素和旧参数转换。虚拟 X 环境五个设置页和悬浮窗打开关闭测试通过。另将程序实际绘制的字体遮罩按 30% 底板和 55% 数字合成到 Banner-Check.pptx 的三个页眉图中，四组数字共 12 项测试通过，窗口在绿底、白底、空白页的目标横坐标分别为 1675、1686、1576。
- Windows 原生分层窗口绘制、现场取屏、投影焦点及动画观感待实测。用 tests/Quiet-Check.pptx（由 tests/make_quiet_demo.py 生成，已校验四页）逐页停留 5 秒，再反复快速翻页。检查确认前原位淡显、无滑行、空位不足时降遮挡、连续回位、关闭淡入与关闭自动回位、悬停及整分钟提醒。核对托盘有无回退提示。双屏和不同 DPI 下重复，观察 GDI 句柄是否稳定。

以下为历史版本说明。当前移位与透明度规则以 1.3.0 为准。

## 1.2.1 长标题与浅色文字

- Overlay.cs 用同一帧绘制悬浮窗并提供其自身像素。LocalEdges.cs 从可见亮度变化中扣除计时器贡献，同时检查原始对比度，兼顾取屏包含和不包含悬浮窗两种情况。跨分块匹配方向相反的笔画边缘。全不透明时无法透视窗口，仍依赖 Office 文字坐标和周边可见信息。
- Placement.cs 增加标题末端余量，页眉页脚区域优先选择距离相近的同行空白。当前位置安全时，连续两次有效画面采样确认原位置无遮挡后再移回。若当前位置出现遮挡则立即重选位置。
- tests/Tests.cs 新增 19 项断言，模拟绿底浅字和白底深字、18% / 40% / 65% 不透明度、图层是否被取屏包含、位置稳定性、直线、关闭与仅淡显模式。
- tests/Banner-Check.pptx 的三页均以图片作为页眉，可用 tests/make_banner_demo.py 重建。另一次 Mono 虚拟显示测试从 PPTX 中提取图片，叠加实际绘制的 192×88 计时器，使用 1920×1080 画布、原点 (1576, 0)、40% 不透明度及 13:47、13:39、11:11、08:58 四组数字。12 次合成检测通过。绿底页标题最右像素为 1651，窗口左沿移至 1675。白底页最右像素为 1680，左沿移至 1686。空白页保持 1576。此项使用新建样例，不是用户原始文件，也没有调用 Windows 实时取屏。现场验收时按 README 的三页测试步骤顺序放映，再倒序回看。

## 1.2.0 受保护视图和页眉避让

- 检查 [ProtectedViewWindow.Presentation](https://learn.microsoft.com/office/vba/api/powerpoint.protectedviewwindow.presentation) 及 [Presentation.SlideShowWindow](https://learn.microsoft.com/office/vba/api/powerpoint.presentation.slideshowwindow)。Windows 路径按 POWERPNT 进程 ID 检查顶层和嵌套放映窗口，结合全屏客户区、标题和上次受保护文稿。仅读取当前状态，不启用编辑。不监听键盘。特殊宿主、全屏工具窗口、多份同名文稿及 Office 策略仍可能导致误判。
- 补充读取 CustomLayout 与 Master 中非占位的文本。LocalEdges.cs 对已知放映客户区内原位置附近做可见像素采样，检查覆盖窗口、连续高对比度笔画与悬浮窗自身透明度。局部图像只在内存中分析，不持久化。独立开关默认开启。用户可关闭。横向搜索最远 520 像素，纵向最多 220 像素。无空位时淡显。
- 新增 24 个模拟断言，覆盖受保护标题识别、不同进程和空标题放映、退出恢复、版式文本、右上角会名。用 1920×1080 画布、水平 89%、垂直 0%、128 和 192 像素两种实际窗口宽度，生成黑白笔画和计时器叠加样本，验证 18%、40%、100% 不透明度时宽标题避让和空白页不误移。测试采用合成像素，未运行真实 Windows 取屏。
- tests/TalkTimer-Check.pptx 为独立的四页测试文件，可通过 python-pptx 1.0 和 tests/make_demo.py 重建。已校验压缩包并回读确认四页的会名分别位于无、当前页、版式、无。Windows 上请分别验证正常视图与实际受保护视图，不要为测试放宽安全设置；切换 F5、Esc、Shift+F5，检查倒计时、托盘识别状态和悬浮位置。另关闭本地检测核对 Office 可读时的版式识别。上述实机操作待验证。

## 自动触发和避让基础机制

- src/Windows.cs 约每 400 至 600 ms 独立枚举可见窗口，核对 POWERPNT 进程、PPTFrameClass、screenClass 或 PPTSlideShowWindowClass。Office 连接超过 1.5 秒未更新时也可按窗口工作。src/Detection.cs 在 Office 连接后将临时标识关联到文稿路径，保留正在进行的会话。仅窗口识别依赖标题和句柄，无法保证同名文件、跨进程重启或特殊窗口化放映的识别。旧版未连接时完全依赖 COM，无法从截图单独确定现场失败的具体原因。
- src/Placement.cs 将当前页 TextRange 边界按比例映射到放映客户区，考虑黑边和负坐标，添加 6 像素间距，在原点附近进行有限网格搜索。布局按页面和客户区缓存，约 12 秒后重读。单层超出 200 个对象或页面采样预算约 850 ms 时保留已得到的坐标，个别不支持的对象可能跳过。无 OCR，母版和特殊动画不保证避让。
- Windows 10/11 与 Office 2019 及以上回归重点：在退出旧进程后运行 EnableAutoStart.cmd，注销登录后打开本地 PPT，不点击计时器，确认待命和 F5 启动。再试先开 PPT 后启动程序。观察右键菜单识别来源。把窗口放到右上角，用标题占右上角、空白、密集文字三页循环放映，核对移位、回位和淡显，切到第二份 PPT 重复测试。上述实机步骤待验证。

## 已验证

Debian 13、Mono 6.12，交叉编译 Windows AnyCPU GUI 程序。程序集引用仅 mscorlib、System、System.Core、System.Xml、System.Drawing、System.Windows.Forms。1.2 版在 Mono 虚拟 X 显示下单独创建、显示并关闭设置窗和悬浮窗，切换三个设置页通过。此项未调用 Windows 原生显示逻辑。

tests/Tests.cs 共 133 项断言通过，新增模拟窗口标题、Office 延迟绑定、中断、切换报告、文本边界、遮挡淡显和屏幕坐标等测试。使用模拟放映快照，覆盖待命、开始、连续翻页等价采样、切换前台、两种退出模式、手动暂停、同名不同路径、多放映、120 秒边界、超限选择、不限时、结束锁定、重置、手动提前开始、关闭自动识别、屏幕选择及断开、提醒边界、超时、单次提示标志、重启和损坏文件回退。

- 600 秒演讲在第 180 秒退出、190 秒重进，连续模式剩 410 秒，暂停模式剩 420 秒。
- 模拟 24 小时每秒 10 次刷新、每 600 ms 输入一次快照，期末误差 0 ms，仅一个会话。一次运行耗时 1200 ms，强制回收后托管堆增量约 3.5 KB。阻塞约 3.1 秒后对比 UTC 差 2 ms。结果随机器波动，仅代表模型测试，不代表真实整机负载或 24 小时实测。

## Windows 与 Office 待验收

当前环境没有 Windows 11、桌面 PowerPoint、投影或翻页笔。下列项目均需实测。可选集成脚本 tests/PowerPointSmoke.ps1 供 Windows PowerShell 在允许脚本执行的测试机上运行。先关闭其他放映、启动计时器、打开自动识别、使用默认恢复时限。在两种模式下各执行一次。脚本新建临时两页 PPTX，放映、翻页、退出、重入并检查 XML，最后关闭并清理临时文件。脚本本身尚未实机运行。

|测试步骤|检查结果|
|---|---|
|在 Office 2016 与新版 Microsoft 365、32/64 位 Office 各试一次；启动计时器两次，双击打开本地 PPT|托盘仅一个图标，出现待命时间，设置持久化|
|F5、Shift+F5，连续动画、跳页、翻页笔、Alt+Tab，拖动后直接按方向键|每轮只启动一次，焦点留在放映，切应用不重置，窗口无抖动|
|设 01:05，移开鼠标，观察 01:00、00:10、归零和 +00:23；另将黄色阈值调至 30 秒测试高亮持续时间|先黄后红，归零无对话框，提示音开启仅一次，超时正确；整分钟高亮约 3 秒|
|两种模式各在 07:00 按 Esc，等 10 秒后从当前页重放；另试超限、手动暂停、结束和重置|约 06:50 或 07:00，允许采样延迟；超限提示选择，手动状态保留，结束后能另开一轮|
|打开两个同名文件，交替放映，关闭一个再打开|按路径恢复，不串轮|
|扩展、复制、演讲者视图、混合 100%/150% DPI、负坐标布局、拔插投影、调分辨率|四种显示模式正确，同步无漂移，断开后窗口可见或按隐私规则隐藏|
|拖动、缩放、隐藏、重启、任务管理器结束进程后重开，验证登录启动|设置保留，隐藏期间继续计时，恢复检查点，无重复实例|
|连续放映 8 小时并与外部秒表对照，每小时记录 CPU、工作集、句柄与 GDI 对象数|检查累计偏差、内存或句柄持续增长及 Office 退出后有无残留进程|

已知边界包括 Office 注册延迟、不同权限、受保护视图、多个独立 Office 进程、未保存或改名文件、非常短的退出再进入、其他置顶软件和特殊全屏环境。采样与 Office 响应会影响起止识别精度。演讲者屏由显示器布局推断，无法保证识别所有会议室布线。本版未签名。

## 维护和构建

Windows 11 在项目目录执行 build.cmd，调用系统 .NET Framework C# 编译器，先跑测试再输出 bin\TalkTimer.exe 和配置文件。Linux 可用 Mono 6.12（mcs、mono、System.Windows.Forms、System.Drawing）执行 sh build-mono.sh。测试不要求安装 Office。发布时将 EXE、同名 .config、README.md、TESTING.md 和 EnableAutoStart.cmd 放入 ZIP，排除 Tests.exe、用户设置及 PPT。升级时同步修改程序集版本、文档与标签，保留 XML 字段兼容性并测试旧版数据。新演示软件可将自身状态转换为 Snapshot，时间规则和界面独立于 Office 接口。

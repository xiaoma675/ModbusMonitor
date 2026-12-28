工业级多设备 Modbus 数据采集与实时曲线系统
一、项目简介
本项目是一套基于 .NET 8 与 WPF 的工业监控软件，支持多设备 Modbus TCP 与 Modbus RTU 数据采集、实时趋势曲线、功率分布环形图、设备状态监控、报警管理、设备控制、参数设置、历史数据持久化与数据导出。

系统按 64 台设备规模设计，支持设备分组、连接共享、批量寄存器读取、断线退避重连、实时与历史双通道背压控制，以及暗色工业看板界面。

系统严格遵循零模拟数据原则：所有数值、状态、曲线和图表均来自真实 Modbus 通信或真实历史数据。
未配置设备、未启动监控、设备离线或数据超时时，界面显示双横线、空态或停更状态，不生成随机值，不填充默认曲线。

二、技术栈与版本
运行环境：net8.0-windows、WPF。
依赖版本需锁定一致，避免降级与重载冲突：
NModbus 3.0.81；ScottPlot.WPF 5.0.47；SkiaSharp 2.88.9；SkiaSharp.Views.WPF 2.88.9；
CommunityToolkit.Mvvm 8.2.2；Microsoft.Data.Sqlite 8.0.0；System.IO.Ports 8.0.0。

三、核心功能
支持保持/输入寄存器、线圈、离散输入；Bool、16/32/64位整浮点；ABCD/CDAB/BADC/DCBA 字节序；连续地址合并批量读取；
TCP 共享/独占与 RTU 串口分组；错峰启动与指数退避重连；实时与历史双通道背压；报警回差与线程安全；控制二次确认；CSV 导出；优雅关闭落盘。

四、项目结构
ModbusMonitor
├─ App.xaml      全局暗色主题与转换器资源。 
├─ App.xaml.cs
├─ MainWindow.xaml   三列看板布局（左状态/实时/告警，中2×2趋势与环形图，右系统/控制/参数）  
├─ MainWindow.xaml.cs
├─ Models.cs    
├─ Converters.cs   模型枚举与值转换。
├─ devices.json      设备与看板唯一配置源
├─ Controls      DonutChart 环形图、TrendTheme 趋势主题。
│ ├─ DonutChart.cs
│ └─ TrendTheme.cs
├─ Services         配置加载、滑动窗口、读取计划、传输组、设备会话、采集宿主、遥测枢纽、值存储、SQLite 历史、历史写入、报警引擎
│ ├─ ConfigLoader.cs
│ ├─ SlidingWindow.cs
│ ├─ ReadPlanBuilder.cs
│ ├─ TransportGroups.cs
│ ├─ DeviceSession.cs
│ ├─ AcquisitionHost.cs
│ ├─ TelemetryHub.cs
│ ├─ TagValueStore.cs
│ ├─ SqliteHistoryStore.cs
│ ├─ HistoryWriter.cs
│ └─ AlarmEngine.cs
└─ ViewModels   MainViewModel 及列表项视图模型。
└─ MainViewModel.cs

五、快速运行
还原 NuGet，确认 ScottPlot 与 SkiaSharp 版本匹配。

准备 devices.json，并设为复制到输出目录。

启动程序，点击“开始监控”。

需要快照时点击“导出数据”。

关闭窗口时等待采集停止、通道排空与历史提交完成再退出。
无 devices.json 时界面保持空态。

六、配置要点
devices.json 包含四部分：
设备：编号、名称、模式、地址/串口、站号、轮询周期、连接模式、超时、测点列表。
测点：编号、寄存器类型、地址、数据类型、字节序、比例/偏移、单位。
看板：实时项、三张趋势绑定、环形图四分段、默认采集间隔与阈值。
报警与控制：条件/阈值/回差/级别；控制目标设备/地址/写入值/颜色。

七、64 台部署建议
TCP：同网关多站共享连接串行，独立设备独占连接并行。
RTU：同串口必须串行，9600bps 约承载 10~20 请求/秒；多设备时提高波特率、合并地址、延长慢变测点周期或使用多串口。
通道：实时通道有界丢最旧；历史通道有界非阻塞并统计丢弃；启动限并发加随机延迟。

八、零模拟数据表现
无配置：无设备/无实时项/无控制按钮/空趋势网格/环形图暂无数据。
未启动：实时值双横线，环形图空态，状态关闭。
离线或超时：实时值双横线，曲线停更，环形图不保留旧比例。
停止监控：保留最后真实曲线画面不再重绘，数值清空为双横线。

九、常见问题
版本降级：锁定 SkiaSharp 与 Views 同版本。
文件被占用：结束旧进程，删 bin、obj、.vs 后重新生成。
界面空白：检查 devices.json 是否存在、复制到输出目录、编号是否为空或重复。
设备重连：核对 IP/端口/串口/波特率/站号/地址/类型/字节序与超时。

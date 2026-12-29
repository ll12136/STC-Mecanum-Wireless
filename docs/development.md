# 协议与开发

[返回首页](../README.md) · [接线图](../wiring.png)

## 串口协议

无线透传，9600 bit/s，8 数据位、无校验、1 停止位，无硬件流控。每帧 5 字节，不加换行，直接发送字符 W 不能启动。车端只收不发，主机的 TX 计数、目标 PWM 和轮向不代表实际车速或应答。

| 偏移 | 内容 |
| --- | --- |
| 0 | 固定帧头 `0xA5` |
| 1 | 8 位序号，每帧递增，255 后回 0 |
| 2 | ASCII 命令：X 锁停并重同步、M 静止解锁、N 中立、W/S/A/D/Q/E 运动 |
| 3 | X/M/N 为 0；运动使用整数百分数，控制台限制 10～70，步长 5 |
| 4 | CRC-8/ATM，前 4 字节，初始 0，多项式 0x07，MSB 优先，结果不异或 |

- 控制端连接先发 X，解锁发 X、M，约每 50 ms 续发当前状态；松键发 N。桌面发送间隔达到 180 ms 或网页调度间隔超过 200 ms 时请求锁停。X 可重置序号窗口，其他命令需要新序号。CRC 用于传输检错，不提供身份认证。只在可信、配对正确的链路使用。
- 车端 Timer 1 模式 2 提供串口时钟。Timer 0 每 230 个机器周期中断一次，20 步一周期，标称约 200 Hz 开环 PWM。起步缓升，换向先关闭输出约 80 ms，约 300 ms 无新有效帧则锁停，需重新解锁。实际时间受时钟和调度影响。
- 轮序为左前、右前、左后、右后。P1 目标掩码：W=55、S=AA、A=66、D=99、Q=96、E=69（十六进制）。如修改 [wheels.h](../firmware/wheels.h)，同步维护控制端预览及测试。

## 本地离线测试

在仓库根目录运行。测试使用模拟寄存器、串口替身或离屏窗口，不向小车发送数据。无需安装 npm 包。

**桌面版**：Windows x64，.NET Framework 4.8，PowerShell 7，Visual Studio 2022 的 Roslyn C# 编译器。用开发者环境让 `csc.exe` 指向 Roslyn，不是系统旧版编译器。

```powershell
pwsh.exe -NoLogo -NoProfile -Command "& './desktop/build.ps1'"
```

严格编译、协议测试、虚拟端口选择和 WPF 离屏检查通过后，根目录会生成 `麦轮遥控台.exe`。测试日志在 `desktop/checks/` 下，不应随源码提交。

**网页和固件模拟**：Node.js 18+，以及能找到 `cl.exe` 和开发头文件的 MSVC 环境。逐行执行，上一行成功后再继续：

```powershell
node.exe ./tests/console-test.cjs
cl.exe /nologo /TC /W3 /O2 /Fecontroller-test.exe tests/controller.c firmware/car.c
./controller-test.exe
```

**实际固件**：用 Keil µVision + C51 打开 [ManualX.uvproj](../ManualX.uvproj)，点「Project → Rebuild all target files」。工程使用 AT89C52 兼容寄存器模板，物理目标仍是 [STC89](hardware.md)。检查编译输出和 `Objects/ManualX.hex`；不会自动替换已发布的 [firmware/ManualX.hex](../firmware/ManualX.hex)。不同工具链可能产生不同二进制，重建后请重新验证，不要直接用到行驶中的车辆。

## 发行包校验

下载同一 Release 的 `SHA256SUMS.txt` 与 ZIP，在下载目录打开 PowerShell 7：

```powershell
(Get-FileHash -Algorithm SHA256 -LiteralPath './STC-Mecanum-Windows.zip').Hash
```

输出应与清单中 ZIP 对应的整行哈希相同（不区分大小写）。不一致请勿运行。Windows 程序没有商业代码签名；请从本仓库获取，不要为运行它关闭系统防护。

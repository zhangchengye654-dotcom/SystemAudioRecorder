# 电脑内部音频录制器

**SystemAudioRecorder** 在 Windows 上录制扬声器或耳机正在播放的声音。选择一个输出设备，按 F9 开始，按 F11 保存为 MP3 或 WAV。录音留在你选择的文件夹里。

[**下载 Windows 版 ZIP**](https://github.com/zhangchengye654-dotcom/SystemAudioRecorder/releases/download/v2.0.0/SystemAudioRecorder-v2.0.0-Windows.zip)　·　[版本说明与校验文件](https://github.com/zhangchengye654-dotcom/SystemAudioRecorder/releases/latest)　·　[English](#english)

![电脑内部音频录制器的录制窗口，含双声道电平、设备与输出选项](docs/recording.png)

*示意图由程序界面和模拟电平生成。*

## 第一次录音

1. 下载上面的 ZIP，完整解压到本地文件夹，双击 **SystemAudioRecorder.exe**。保留同目录的两个 DLL 和配置文件。
2. 播放一段你可以录制的音频。确认「输出设备」与实际播放设备一致，选择保存目录，默认在「音乐 → 系统录音」。
3. 按 **F9** 开始。L、R 分别显示左右声道峰值。若一直显示「等待系统声音」，先检查设备是否选对。
4. 按 **F10** 暂停或继续，按 **F11** 停止。等待「已保存」，点击「定位录音」选中文件。

窗口内直接使用功能键。需要从其他应用控制时，开启「全局快捷键」，使用 **Ctrl + Alt + F9 / F10 / F11**。默认关闭，注册冲突时保留窗口快捷键。

## 选哪种格式

| 需求 | 建议选项 | 说明 |
| --- | --- | --- |
| 平时收听或分享 | MP3 | 默认 320 kbps，也可选 128、192、256 kbps |
| 剪辑、后期 | WAV · 24 位 | 保留设备采样率，避免 MP3 有损编码 |
| 兼容旧软件 | WAV · 16 位 | 双声道 PCM，48 kHz 时每分钟约 11.5 MB |
| 同时存一份原始 PCM | MP3 + WAV · 16 位 | 同一段录音生成两个文件 |

**立体声**保留左右差异。多声道输入按扬声器位置混合，中置对白送到两侧，给叠加峰值留出余量。设备未提供布局时按常见排列推断，特殊声卡建议先试录。**双声道相同**将左右取平均并复制，两边内容一致。它适合单边偏响的素材，也可能使反相内容抵消。

24 位存储不会恢复声源已经损失的信息。录音器接收的是 Windows 播放设备的混音。它会录下同一设备上的其他应用和通知声，请先关闭不需要的音源。

## 保存与故障处理

- **没有声音**　换了耳机或蓝牙设备时，停止当前录制，点「刷新设备」重新选择。录制中不会自动切换到另一设备。未收到任何音频帧时不会生成空录音。设备实际送来的全零样本会保留。
- **暂停和静音**　暂停期间的数据不会写入。从首个音频包开始计时，遇到系统停止送包的长空隙，会根据经过时间近似补静音，忽略约 250 毫秒以内的抖动。超过 30 分钟的单次空隙会在下一包或停止时触发保护。需要逐帧同步的工作请先校准。
- **录音中断**　程序在保存目录写入 `.partial.wav`，持续收到数据时约每秒更新 WAV 文件头。正常停止后先封存 WAV 再转码。设备中断或 MP3 编码失败时尽量保留 WAV。异常退出后如发现临时文件，请先复制再尝试播放或修复，最后一段可能不完整。
- **磁盘空间**　录制 MP3 也要预留 WAV 和转码空间。单次录音的 PCM 数据接近 3.9 GB 时会停止并保留已有内容。48 kHz 双声道下，16 位约 5 小时 38 分钟，24 位约 3 小时 46 分钟。长录音请提前分段。
- **MP3 导出**　使用 Windows Media Foundation。输入是 32、44.1、48 kHz 时保留采样率，其他采样率转换到 48 kHz。导出后检查文件可解码、声道、采样率及明显的时长缺失。缺少系统媒体组件时可选择 WAV。
- **偏好与隐私**　程序通过 WASAPI 回环录制输出，不直接采集麦克风。若麦克风已被其他软件回放到该设备，也会被录入。程序没有联网、上传或遥测功能。保存目录、设备标识、格式和快捷键偏好保存在 `%LOCALAPPDATA%\SystemAudioRecorder\settings-v2.txt`。退出后删除该文件可重置偏好。请在有权录制的场景使用。

## 环境与构建

目标环境为 Windows 10 / 11，需 .NET Framework 4.8 或更高兼容版本。下载包无需安装开发工具，当前版本未做商业代码签名。

在源码目录打开命令提示符，运行以下任一命令。

```bat
build.bat
build.bat -Test
build.bat -Package
```

- 默认通过系统 C# 编译器构建，输出在 `bin`。首次构建从 NuGet 下载 NAudio.Core 和 NAudio.Wasapi 2.3.0，核对 SHA-256 后使用。后续可复用 `.packages` 缓存。
- `-Test` 使用模拟设备和合成数据，覆盖声道路由、位深、暂停、空数据、异常断开、文件保护及 16 组 MP3 参数。测试不会开启系统录音。编码测试需要 Windows 媒体组件。
- `-Package` 先运行测试，再生成仅含运行文件、许可、说明的 ZIP 和 SHA-256 校验文件。`-Preview` 在 `bin\preview` 中生成文档截图和图标。
- 也可用支持 .NET Framework 4.8 的 Visual Studio 打开 `SystemAudioRecorder.csproj`。发布包由上面的批处理构建。

## English

**SystemAudioRecorder** records Windows playback audio locally via WASAPI loopback. [Download the Windows ZIP](https://github.com/zhangchengye654-dotcom/SystemAudioRecorder/releases/latest), extract all files, and run **SystemAudioRecorder.exe**. The interface is in Simplified Chinese. Select the active playback device and output folder. F9 starts recording, F10 pauses or resumes, and F11 stops and saves. Optional system-wide shortcuts use Ctrl + Alt plus the same function keys.

Exports stereo MP3, 16/24-bit PCM WAV, or both MP3 and 16-bit WAV. Recording first writes a local WAV. The app keeps it if MP3 conversion fails. Requires Windows with .NET Framework 4.8 and Media Foundation for MP3. No telemetry or network upload.

## 许可

源码采用 [MIT 许可](LICENSE)。NAudio 的许可见 [第三方声明](THIRD-PARTY-NOTICES.md)。

![WalkMic 随行麦克风。安卓手机通过局域网把声音传到 Windows 电脑，无需蓝牙或 USB。](docs/walkmic.png)

# WalkMic · 随行麦克风

没有麦克风？看了一圈，觉得贵，又不知道选哪款？**你可能没有麦克风，但口袋里就有一部手机。**

临时开会、语音输入，或是边走边聊，用手边的安卓手机就能省下买麦克风的钱。首次在电脑上装好虚拟声卡、配对一次，以后打开接收端，在手机上点「开始传音」就能用。

**手机收音 → 局域网实时传输 → Windows 虚拟麦克风**

手机和电脑连到同一个局域网就行。手机连 Wi-Fi，电脑插网线也可以。无需蓝牙配对、USB 线或云端账号。锁屏后仍可传音，还能在多台电脑间切换。

**支持平台**　Android 8 及以上（发送端） · Windows 10/11 x64（接收端）

**[下载 Windows x64](https://github.com/FebFrost/WalkMic/releases/latest/download/WalkMic.exe) · [下载 Android 8+](https://github.com/FebFrost/WalkMic/releases/latest/download/WalkMic.apk) · [版本说明和校验值](https://github.com/FebFrost/WalkMic/releases/latest)**

## 第一次使用

1. 在 Windows 10/11 x64 打开 WalkMic.exe。若缺少 VB-CABLE，点「下载驱动 ZIP」，直链失效时点「打开官网」前往 [VB-Audio](https://vb-audio.com/Cable/)。完整解压，以管理员身份运行 VBCABLE_Setup_x64.exe。安装完成并保存工作后，点「重启电脑」并确认。已有驱动可点「重新检测」。
2. 重启后重新打开 WalkMic.exe。已包含 .NET 运行环境。若有多块网卡，选择和手机同一局域网的地址。只在可信专用网络允许 TCP 38577 入站，无需公网端口映射。
3. 在手机安装 WalkMic.apk，输入电脑窗口中的 IPv4，点 **开始传音** 并授权。首次连接时，在电脑主窗口点 **允许**，再在手机点 **信任并传音**。两端各有 45 秒确认时间，不用输入配对码。以后直接点已保存的电脑即可。
4. 在需要语音的程序中选 **CABLE Output (VB-Audio Virtual Cable)** 作为麦克风。接收端向 CABLE Input 送音。先用录音回放试听，回放音量从低开始。
5. 第二台电脑也要单独配对。手机在「我的电脑」里保存别名、地址和图标，点卡片即可切换。地址改变时可在编辑中修改。

### 已装驱动却找不到 CABLE Input？

远程桌面可能只向应用显示「远程音频」。可直接在主机上登录，或在发起连接的电脑打开「远程桌面连接 → 显示选项 → 本地资源 → 远程音频 → 设置」，选「在远程计算机上播放」和「不录制」。断开后用新设置重连，点「重新检测」。这样声音会留在主机，客户端麦克风也不会转发到主机。

本机登录时，按 Win + R 运行 mmsys.cpl，在「播放」中显示已禁用设备，确认 CABLE Input 已启用。刚安装驱动时可能需要重启。

## 调音和退出

- 声音太小先检查手机的原始与发送电平，再调手机和电脑增益。轻声断字时降低开门阈值，拉到最左端可关闭。基础降噪无法完全隔离背景人声。
- 录音只存内存，最长 60 秒。重录覆盖上一次，退出时清空。回放时暂停向虚拟麦克风送音。
- 「我的麦很炸吗？」会跳过降噪和噪声门，加入压缩和失真，响度可能明显增加。默认关闭。
- 点通知正文回到应用，断线后可选「重新连接」。点「停止传音」或关闭电脑接收端可停止。意外断线会自动重试约一分钟。
- 连接不上时，检查访客网络隔离、VPN、网卡、防火墙和两端版本。每台电脑同时接收一部手机。开始传音后若有其他程序也要播放到 CABLE Input，请留意独占模式冲突。

## 数据和配对

电脑首次使用时生成本机证书及配对凭据，用 Windows 当前用户的数据保护功能保存至 %LOCALAPPDATA%\WalkMic。首次连接采用首次使用时信任（TOFU）。电脑显示请求方 IP，收到允许后才下发凭据。手机确认后保存服务器证书指纹，重新连接成功后才开始采集。首次连接没有独立的身份校验，只在可信局域网内操作，拒绝陌生请求。后续连接核对完整指纹和此电脑的凭据。已配对手机共用该电脑的访问凭据。手机在应用私有存储中保留电脑列表、配对数据、音量和采集偏好。

请勿分享配置文件。要撤销访问，请先停止传音，在电脑点「手机配对 → 撤销全部配对」。如果旧凭据失效，手机提示配对失败后再次连接并在两端确认。新设备请将两端都升级到 1.7.0 或更高版本。项目没有经过独立安全审计。

## 构建与测试

使用 Windows、PowerShell 7.4+、.NET 8 SDK、JDK 17 及 Android SDK Platform 34、Build Tools 34.0.0。签名密钥和密码文件放在仓库外，密码文件首行为密钥库密码。使用自己的单密钥 PKCS12，私钥密码与库密码一致。

```powershell
dotnet restore windows/Receiver.csproj --locked-mode
dotnet publish windows/Receiver.csproj -c Release --no-restore -o build
./build-android.ps1 -Sdk $env:ANDROID_HOME -Keystore $env:WALKMIC_KEYSTORE -PasswordFile $env:WALKMIC_PASSWORD_FILE
```

在独立测试目录运行 build/WalkMic.exe --check-controls 可测试控件绑定。用 javac 编译 android/Link.java、android/Computers.java 和 tests 下两个 Java 文件。运行 app.walkmic.mobile.BookTest 测试历史记录。启动 WalkMic.exe --test 后，在同一工作目录运行 app.walkmic.mobile.Loopback，测试拒绝与允许新设备、拒绝错误凭据、重连与模拟音频收发。测试模式仅监听本机环回地址，使用临时身份并写入诊断日志。

## 许可

WalkMic 源码和原创图标采用 [MIT](LICENSE)。Windows 依赖的许可见 [第三方声明](THIRD-PARTY-NOTICES.txt)。VB-CABLE 由其作者单独提供，遵循其自身许可，未集成在本项目中。

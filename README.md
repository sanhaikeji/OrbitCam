# OrbitCam 桌面宠物

本项目由GPT-6.3-Astra完成

![](https://w.saobby.com/w/as5njv02)


OrbitCam 挂在 Windows 桌面上沿。Codex 开始工作时，红眼旁会出现生成速度和用量读数。任务结束 5 秒后，读数自动收起。

![OrbitCam 左右朝向及明暗背景下的投影效果](docs/preview.png)

图中的速度与额度为演示数据。机身使用两张固定视图，切换朝向时顶部转轴保持原位。

## 开始使用

在装有 .NET Framework 4.8 的 64 位 Windows 上，从 [最新版本](https://github.com/sanhaikeji/OrbitCam/releases/latest) 下载并运行 `OrbitCam.exe`。图片已嵌入程序，无需安装 Python。没有 Codex 会话时也能使用桌宠和专注计时。

**先按住 Shift，再把鼠标移到机身上。** 默认开启鼠标避让，直接移入会让桌宠暂时隐藏。移开约 700 毫秒后，它会自动回来。

| 操作 | 效果 |
| --- | --- |
| 点击红眼 | 收到回应，或查看专注剩余时间 |
| 点击机身其他位置 | 切换左、右朝向 |
| 横向拖动或滚动滚轮 | 沿屏幕上沿移动，或调整大小 |
| Shift + 点击投影 | 展开或收起速度趋势与额度重置时间 |
| 右键机身 | 打开控制台，选择 5、25 或 50 分钟专注计时 |
| 右键托盘图标 | 调整鼠标避让、穿透、投影字色，或退出 |
| 双击托盘图标 | 恢复显示并关闭鼠标穿透 |

## 读数与隐私

- **tok/s** 根据相邻用量事件的输出 Token 增量和时间差估算。工具等待会拉低读数，数据随日志事件更新。
- **近 60 秒消耗** 统计当前所选会话最近一分钟的总 Token 增量，包含输入和输出。多个会话并行时优先显示最近活跃的任务。
- **5H 和 7D** 显示日志提供的剩余额度。缺少数据时显示占位线。若没有投影，请确认本机有正在写入的 Codex 会话，并检查托盘中的「Codex 视线投影」设置。

程序在本机读取 `%CODEX_HOME%\sessions` 下的会话日志。未设置该变量时使用 `%USERPROFILE%\.codex\sessions`。自动字色模式约每 50 毫秒采样一次投影区域，按局部背景调整字色。日常运行不保存屏幕采样，也不上传日志。偏好保存在 `%LOCALAPPDATA%\OrbitCam-Desk\position.txt`。

## 导入本地皮肤

右键托盘图标，选择 **机身皮肤 → 导入 PNG**。推荐使用透明背景，每张图片最大 32 MiB，宽和高各不超过 4096 像素。

- 选一张左视图时，程序自动镜像生成右视图。
- 同时选两张时按文件名顺序分配左右视图，建议使用 `01-left.png` 和 `02-right.png`。
- 自定义皮肤把图片中心作为镜头点击区，投影线与图片中心等高。
- 本地文件路径保存在 `%LOCALAPPDATA%\OrbitCam-Desk\skin.txt`。重启时若无法读取原文件，程序会使用默认摄像头。也可从同一菜单恢复默认。

## 构建与自检

在仓库根目录用 Windows PowerShell 执行以下命令。构建脚本调用 64 位 .NET Framework 自带的 C# 编译器，运行时由 WPF 绘制默认摄像头。

```powershell
.\build.ps1
.\output\desktop\OrbitCam.exe
```

自检可与桌宠同时运行。测试覆盖朝向、避让、计时、用量计算、投影显示和六种方向的分色。

```powershell
New-Item -ItemType Directory -Force tmp\check | Out-Null
Start-Process .\output\desktop\OrbitCam.exe -ArgumentList '--check tmp\check' -Wait
Get-Content tmp\check\result.txt
```

自检会在 `tmp/check` 写入测试图及本机用量摘要。分享结果前请检查内容。

## 许可和设计参考

代码、文档和原创默认摄像头采用 [MIT 许可证](LICENSE)。本项目为独立开发，与电影片方及 OpenAI 无隶属关系。

对 550W 设计感兴趣的读者可查阅电影流浪地球发布的[《流浪地球 2》美术设定「UEG」篇](https://www.gcores.com/articles/162106)。仓库和下载包不含电影设定图。请自行取得有权使用的素材，第三方图片不适用本项目的许可证。

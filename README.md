# 🏰 梦想之城 MCLauncher

> 类PCL2风格的Minecraft启动器 | 毛玻璃UI | 一键部署Java | 梦想之城专属

---

## ✨ 功能特性

### 🎨 UI界面
- **毛玻璃动画**：Win11液态玻璃风格，动态光斑+光泽流动效果
- **深色主题**：类PCL2深色主题，圆润按钮，高可视化
- **主题颜色**：支持蓝/紫/绿/橙/红/青6种主题色自由切换

### 🎮 游戏功能
- **离线账号管理**：添加/选择/删除离线账号
- **皮肤上传**：支持上传PNG皮肤，自动识别头像
- **版本管理**：自动扫描`versions`目录
- **官方版本下载**：从 Mojang 官方下载游戏版本（包括库文件、资源、原生库）
- **版本隔离**（可选）：每个版本使用独立的游戏目录，互不干扰
- **FPS限制**：30-120 FPS可调滑块
- **全屏启动**：默认全屏，可关闭
- **服务器直连**：内置梦想之城服务器地址，一键加入

### 🛠 Mod支持
- **拖放添加**：将`.jar`文件拖入窗口即可添加到当前版本
- **Mod管理**：查看/删除已添加的Mod
- **独立Mod目录**：各版本Mod互不干扰

### ⚡ 性能
- **Java一键部署**：自动检测MC版本，下载对应Java（Eclipse Adoptium官方源）
- **资源监控**：实时显示CPU/内存/游戏进程内存使用
- **智能动效**：无独显/低配置时自动关闭毛玻璃和动画
- **轻薄本适配**：默认内存2GB，适用于无独显设备

### 🔔 通知
- **Windows气泡通知**：游戏启动/Java安装完成等事件实时通知

---

## 🛠 构建说明

### 前置要求
安装 **.NET 8 SDK**：https://dotnet.microsoft.com/download/dotnet/8.0

### 构建步骤
```bash
# 方法1：一键构建（Windows）
双击运行 build.bat

# 方法2：命令行
dotnet restore
dotnet publish MCLauncher/MCLauncher.csproj -c Release -o ./dist ^
    -p:PublishSingleFile=true -p:SelfContained=true ^
    -p:RuntimeIdentifier=win-x64
```

### 运行
构建完成后，`dist/MCLauncher.exe` 即为可执行文件。

---

## 📁 目录结构

```
MCLauncher/
├── MCLauncher.sln          # VS解决方案文件
├── build.bat               # 构建脚本
├── apis.json               # API配置文件（方便后期修改）
└── MCLauncher/
    ├── MCLauncher.csproj   # 项目文件
    ├── App.xaml            # 应用入口
    ├── Models/              # 数据模型
    ├── Services/            # 核心服务
    ├── Views/               # 页面视图
    ├── Themes/              # 毛玻璃主题
    └── Controls/            # 自定义控件
```

---

## ⚙️ 配置文件

所有配置保存在：`%APPDATA%\MCLauncher\config.json`

服务器地址/主题颜色等可在UI中直接修改。

API端点配置在 `apis.json`，方便后期修改官方资源地址。

---

## 🎯 默认配置

| 项目 | 默认值 |
|------|--------|
| 服务器 | s203.singsi.cn:19276 |
| 服务器名称 | 梦想之城 |
| 游戏版本 | 1.20.1 |
| 启动模式 | 全屏 + 自动加入服务器 |
| FPS限制 | 60 |
| 最大内存 | 2048 MB |
| 主题色 | 蓝色 |
| 动效 | 启用（自动降级） |
| 版本隔离 | 关闭 |
| 自动下载Java | 启用 |

---

## 📌 注意事项

- 首次运行会自动检测性能，无独显时关闭毛玻璃动效
- Mod文件需放在版本对应的 `mods/版本号/` 目录
- Java自动部署使用Eclipse Adoptium官方源，**不二次分发**
- 游戏本体文件需要自己下载或从官方启动器安装

---

**祝游戏愉快！🏰⛏️**

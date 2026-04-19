@echo off
chcp 65001 >nul
echo ============================================
echo   XCLauncher 构建脚本 (增强保护版)
echo   作者: shuming890  联系我: 3981603584
echo ============================================
echo.

:: 检查 .NET SDK
dotnet --version >nul 2>&1
if errorlevel 1 (
    echo [错误] 未检测到 .NET SDK！
    pause
    exit /b 1
)
echo [OK] .NET SDK: 
dotnet --version
echo.

:: 清理
echo [准备] 清理旧文件...
if exist D:\MCLauncher_Build rmdir /s /q D:\MCLauncher_Build
echo.

:: 发布单文件
echo [1/2] 正在编译并打包...
dotnet publish MCLauncher\MCLauncher.csproj -c Release -o D:\MCLauncher_Build ^
    -p:PublishSingleFile=true ^
    -p:SelfContained=true ^
    -p:IncludeNativeLibrariesForSelfExtract=true ^
    -p:RuntimeIdentifier=win-x64 ^
    -p:EnableCompressionInSingleFile=true ^
    -p:AllowUnsafeBlocks=true ^
    -p:PublishReadyToRun=true ^
    -p:PublishTrimmed=false
echo.

:: 清理调试文件
echo [2/2] 清理调试文件...
if exist "D:\MCLauncher_Build\MCLauncher.pdb" del "D:\MCLauncher_Build\MCLauncher.pdb"
if exist "D:\MCLauncher_Build\*.xml" del "D:\MCLauncher_Build\*.xml"
if exist "D:\MCLauncher_Build\*.json" del "D:\MCLauncher_Build\*.json"
echo.

:: 显示结果
echo ============================================
echo   构建完成！
echo ============================================
echo.
echo 输出: D:\MCLauncher_Build\MCLauncher.exe
for %%A in (D:\MCLauncher_Build\MCLauncher.exe) do echo 大小: %%~zA 字节 ^(约 %%~zA / 1024 / 1024 MB^)
echo.
echo 保护特性:
echo   - 单文件打包 (DLL已嵌入exe)
echo   - ReadyToRun编译
echo   - 调试文件已移除
echo.
echo 作者: shuming890 | QQ: 3981603584
echo.
pause

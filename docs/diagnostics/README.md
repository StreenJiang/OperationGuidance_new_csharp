# 崩溃取证与 GDI 采样

## 1. 托管异常

程序已注册全局异常处理，任何未处理异常会写入 exe 同级目录：

```
<安装目录>\logs\crash.log
```

同时写入 log4net 日志：

```
<安装目录>\logs\yyyy-MM-dd.log
```

> 注意：日志目录基于 **exe 所在目录**，不再依赖进程当前工作目录。

## 2. 原生崩溃（GDI+ / AccessViolation）

原生崩溃不会经过托管异常处理，必须依赖 Windows 错误报告（WER）本地转储。

1. 以管理员权限导入 `enable-wer-localdumps.reg`。
2. 重启软件，复现崩溃。
3. 到 `C:\ProgramData\OperationGuidance\Crashes` 收集 `.dmp`。
4. 用 WinDbg / Visual Studio 打开 dump，查看 `!analyze -v`。

如需关闭，删除对应注册表项：

```
HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\OperationGuidance_new.exe
```

## 3. GDI 长稳观察

运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\measure-gdi.ps1 -ProcessName OperationGuidance_new -Minutes 30
```

判据：GDI 对象数与工作集应保持平稳；若 GDI 数持续单调上升，说明仍有图像/句柄未释放。

## 4. 自动采集 crash.log

现场无需额外工具；用户正常使用，崩溃后直接把 `<安装目录>\logs\crash.log` 发回即可。

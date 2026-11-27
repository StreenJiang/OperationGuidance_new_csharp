# 闪退与 GDI+ 加固：根因诊断（Spec）

日期：2026-11-27
分支：v2.2.x
状态：诊断完成，等待按计划实施

## 1. 现场症状

- 软件运行过程中随机闪退
- 崩溃时没有任何日志
- 没有任何错误弹窗
- 进程直接消失

## 2. 根因结论（按证据强度排序）

| # | 结论 | 证据 | 置信度 |
|---|---|---|---|
| 1 | 程序入口没有任何全局异常兜底 | `OperationGuidance_new/Program.cs:11-42` 无 `ThreadException` / `AppDomain.UnhandledException` / `UnobservedTaskException` / `SetUnhandledExceptionMode` | 确定 |
| 2 | 后台线程直接操作 WinForms 控件与 GDI+ 图像 | `AWorkplaceContentPanel.cs:894,932-981` 在 `Task.Run` 中调用 `DeviceBlock.ResetIconByStatus` / `AddLockMsg`；`AWorkplaceContentPanel.cs:1740` 注释自述曾出现 cross-thread 异常 | 高 |
| 3 | 派生展示图持续重建且旧图不释放 | `DeviceBlock.cs:35-64` 每 2 秒 × 6 类设备重建 Icon + ImageShowing；`AbstractCustomImageTextButton.cs:11-21`、`AProductImageDisplayPanel.cs:40-45` 等替换点未 Dispose | 高 |
| 4 | 后台循环 / async void 缺 try/catch，且有两处必然抛异常的枚举 | `TaskInitializer.cs:28-296` 无 try/catch；`:199-207` 遍历 `IoBoxTasks.Keys` 时 Remove；`AWorkplaceContentPanel.cs:834-847` 枚举中 Remove | 确定存在 |
| 5 | 日志写向相对工作目录，清理逻辑却按 exe 目录查找 | `OperationGuidance_new/App.config:10` `<file value="logs\" />` vs `LogsCleanupUtils.cs:10` BaseDirectory | 确定 |
| 6 | 锁消息集合为非线程安全 `List<string>` | `AWorkplaceContentPanel.cs:170-171,1756-1772` 后台写、UI/锁检查线程读 | 中高 |

补充事实：

- 发布产物为 **win-x86 自包含**（`Properties/PublishProfiles/FolderProfile.pubxml:13`，安装包引用 `win-x86\apphost.exe`），32 位地址空间放大 GDI+/内存问题。
- 开发机 `logs/2026-10-27.log` 中只有设备连接错误，没有崩溃记录——与"崩溃路径不经过 logger"一致。

## 3. 为什么没有日志

1. 托管异常：UI 线程无 handler 时进程直接终止；后台线程异常走 `AppDomain.UnhandledException`，同样无人记录。
2. GDI+ / 原生崩溃（跨线程操作控件、图像句柄损坏）：完全不经过托管异常处理，只能靠 WER crash dump 捕获。
3. log4net 使用相对路径 `logs\`，现场若从其他工作目录启动或安装目录无写权限，日志根本不会出现在预期位置。

## 4. 修复原则

1. 共享静态资源图永不 Dispose。
2. `ProductImageCache` 返回的缓存图永不 Dispose。
3. 派生展示图由创建它的控件独占，替换前必须 Dispose 旧值。
4. 任何 GDI+ 改动不得改变图像来源、尺寸计算、旋转/裁剪顺序、显示位置。

## 5. GDI+ 归属审计摘要

- **A 类（共享，只读）**：`Properties.Resources.*`、`_defaultImage`、`_barCodeImage`、`LoginView.Back`、`_mainMenuLogo`、`_clockwiseIcon/_anticlockwiseIcon`、`_foldedIcon/_unfoldedIcon`、设备状态图标。
- **B 类（缓存）**：`ProductImageCache` / `MainUtils.GetProductImage` 返回对象。
- **C 类（派生，需释放）**：`ImageShowing`、`ProductDefaultImageShowing`、DeviceBlock 图标、各控件的 `*Showing` 字段、Paint 内临时图、PictureBox.Image 赋值。
- **D 类（产品图管道）**：`ProductImageFile` 已有 `_ownsImage` 标记，核心逻辑正确，**不改动其所有权语义**。

完整逐点清单见实施计划 `docs/superpowers/plans/2026-11-27-crash-and-gdi-hardening.md`。

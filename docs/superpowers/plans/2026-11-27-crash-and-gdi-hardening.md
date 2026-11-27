# 闪退修复与 GDI+ 加固 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 消除现场"无日志、无弹窗"的静默闪退，并在不改变任何图像显示语义的前提下修复 GDI+ 资源泄漏与跨线程访问。

**Architecture:** 先建立可观测性（全局异常 + crash.log + WER dump + 绝对日志路径），再按"所有权标记"集中修复派生图释放；高频热点（DeviceBlock）改为缓存图标 + 状态变化才重建；最后把后台循环中的 UI 操作封送回 UI 线程，并给长驻循环加兜底。

**Tech Stack:** .NET 6 WinForms (x86 self-contained), log4net 3.3.1, xUnit 2.6.6, WinForms GDI+ (System.Drawing)

**Spec:** `docs/superpowers/specs/2026-11-27-crash-and-gdi-hardening.md`

## Global Constraints

- 目标框架 `net6.0-windows`，发布 `win-x86`，不得改变发布架构。
- MySQL 最低 5.7：不得引入需要更高版本或 `ALTER TABLE ... PREPARE` 的 SQL。
- **共享静态资源图、`ProductImageCache` 缓存图永不 Dispose。**
- **所有图像创建、缩放、旋转、裁剪、显示位置的语义保持不变。**
- **本次全部改动只允许产生一个 commit**；执行期间不得执行 `git commit`，最终由用户手动提交。
- 不得修改 `ProductImageFile` 的 `_ownsImage` 所有权语义。
- 不新增第三方 NuGet 依赖。

## Review Focus

1. 共享资源图或缓存图被误 Dispose → 图片空白、后续 `DrawImage` 抛 `ArgumentException`。
2. `DeviceBlock` "状态未变则跳过"比较错误 → 设备状态变化后图标不刷新，或状态在 NORMAL/ERROR/EMPTY 间来回时显示错误。
3. `CheckDeviceConnections` 封送不完整 → 仍有跨线程访问；或 `BeginInvoke` 在句柄已销毁后抛 `InvalidOperationException`。
4. 全局异常处理器自身抛异常 / 递归记录 / 目标目录无写权限 → 仍然没有 crash.log。
5. 枚举清理修复扩大了删除范围 → 误删仍存在的条码规则。
6. 后台循环吞异常 → 设备断开后不再自动重连。
7. 日志路径改用 PatternString 未生效 → 日志仍写到工作目录。

---

## File Structure

### 新建

| 文件 | 职责 |
|---|---|
| `OperationGuidance_new/Utils/CrashReporter.cs` | 全局异常注册、crash.log 写入、进程信息快照 |
| `OperationGuidance_new/Utils/ThreadSafeStringList.cs` | 线程安全、保持插入顺序的字符串集合（替换 `List<string>`） |
| `docs/diagnostics/enable-wer-localdumps.reg` | 为 `OperationGuidance_new.exe` 启用 WER LocalDumps |
| `docs/diagnostics/README.md` | 崩溃取证与 GDI 采样操作说明 |
| `docs/diagnostics/measure-gdi.ps1` | 采样进程 GDI 对象数 / 工作集 |
| `OperationGuidance_new.Tests/Utils/CrashReporterTests.cs` | 验证 crash.log 写入 |
| `OperationGuidance_new.Tests/Utils/ThreadSafeStringListTests.cs` | 并发增删 + 快照枚举 |
| `OperationGuidance_new.Tests/Utils/SafeRemoveWhereTests.cs` | 字典安全删除 |
| `OperationGuidance_new.Tests/Utils/ReplaceImageTests.cs` | 派生图替换释放语义 |
| `OperationGuidance_new.Tests/Support/StaTestRunner.cs` | 在 STA 线程执行 WinForms 控件测试 |
| `OperationGuidance_new.Tests/Views/DeviceBlockStatusTests.cs` | DeviceBlock 状态缓存 + 引用复用 |

### 修改

| 文件 | 改动 |
|---|---|
| `OperationGuidance_new/Program.cs` | 日志目录初始化、CrashReporter 注册、`throw e`→`throw` |
| `OperationGuidance_new/App.config` | `<file>` 改 `PatternString`，基于 `%property{LogDir}` |
| `OperationGuidance_new/Utils/MainUtils.cs` | 新增 `GetLogsDirectory()` |
| `OperationGuidance_new/Utils/LogsCleanupUtils.cs` | 使用 `MainUtils.GetLogsDirectory()` |
| `OperationGuidance_service/Utils/CommonUtils.cs` | 新增 `SafeRemoveWhere<TKey,TValue>` |
| `OperationGuidance_new/Tasks/TaskInitializer.cs` | 安全删除、重复键容错、循环 try/catch |
| `OperationGuidance_new/Views/AbstractViews/AWorkplaceContentPanel.cs` | 条码规则清理、async void 兜底、线程安全集合、UI 封送 |
| `OperationGuidance_new/Views/LoginView.cs` | `ShowLoginForm` 兜底、`BackShowing` 替换释放 |
| `OperationGuidance_new/Tasks/CommunicationTask.cs` / `SerialPortTask.cs` | `Connect()` 循环兜底 |
| `CustomLibrary/Utils/WidgetUtils.cs` | 新增 `ReplaceImage`、`ReplacePictureBoxImage` |
| `CustomLibrary/Buttons/AbstractClasses/AbstractCustomImageTextButton.cs` | `ImageShowing` 替换释放；`Dispose` 释放展示图 |
| `OperationGuidance_new/Views/ReusableWidgets/AProductImageDisplayPanel.cs` | `ProductDefaultImageShowing` 替换释放；新增 `GetDefaultImageShowing(int side)` |
| `OperationGuidance_new/Views/SubViews/DeviceBlock.cs` | 三图标缓存、状态去重、Dispose 释放 |
| `OperationGuidance_new/Views/SubViews/ProductImageDisplayPanel.cs` | 改用 `GetDefaultImageShowing` |
| `OperationGuidance_new/Views/MissionEditionView.cs` / `MissionEditionView_SCII.cs` | 改用 `GetDefaultImageShowing` |
| `CustomLibrary/PictureBoxes/PictureBoxGroup.cs` | Paint 内临时图 `using` |
| `OperationGuidance_new/Views/SubViews/{Tool,Arm,Communication,SerialPort}DetailFloatingForm.cs` | Paint 内临时图 `using` |
| `CustomLibrary/Panels/CustomMainMenuPanel.cs` | `_mainMenuLogoShowing` 替换释放 |
| `CustomLibrary/ComboBoxes/CustomComboBox.cs` | 两个 Showing 替换释放（`_iconShowing` 为别名，不释放） |
| `CustomLibrary/DateTimePickers/CustomDatePicker.cs` | `_iconShowing` 替换释放 |
| `CustomLibrary/Buttons/DeletableButton.cs` | `_imageShowing` 替换/置空/Dispose 释放 |
| `OperationGuidance_new/Views/SubViews/WorkingProcessPanel.cs` | `_iconShowing` 替换释放 |
| `OperationGuidance_new/Views/SubViews/SidePopUpForm.cs` | `SmallSideImage.Image` 替换释放 |
| `OperationGuidance_new/Views/WorkplaceMissionView.cs` / `_SCII.cs` / `_YF.cs` | `_barCodePictureBox.Image` 替换释放 |
| `OperationGuidance_new/Views/ReusableWidgets/ProductImageFile.cs` | `ImageCrop` 局部展示图释放 |
| `OperationGuidance_new/Views/ReusableWidgets/MissionListPanel.cs` | 封面图所有权转移后释放 |
| `OperationGuidance_new/MainForm.Designer.cs` | 依赖 `LoginView.BackShowing` setter 的释放语义（无逻辑改动） |

> 明确**不改动**：`ProductImageCache.cs`、`MainUtils.LoadProductImageFromDisk`、`CommonUtils.ImageToBase64/ImageBase64ToImage`、`ResxUtils.Load`、`WidgetUtils.ResizeImage/RotateImage/NormalizeImageHandle` 的内部算法，以及所有 `ProductImageFile` 所有权语义。

---

## Task 1: 可观测性（全局异常 + crash.log + 日志路径）

**Files:**
- Create: `OperationGuidance_new/Utils/CrashReporter.cs`
- Create: `docs/diagnostics/enable-wer-localdumps.reg`
- Create: `docs/diagnostics/README.md`
- Modify: `OperationGuidance_new/Program.cs`
- Modify: `OperationGuidance_new/App.config`
- Modify: `OperationGuidance_new/Utils/MainUtils.cs`
- Modify: `OperationGuidance_new/Utils/LogsCleanupUtils.cs`
- Test: `OperationGuidance_new.Tests/Utils/CrashReporterTests.cs`

**Interfaces:**
- Produces:
  - `CrashReporter.Initialize()` — 注册三个全局异常入口；必须在 `ApplicationConfiguration.Initialize()` 之后、创建任何窗体之前调用。
  - `CrashReporter.LogException(Exception? ex, string source)` — 线程安全追加到 `AppDomain.CurrentDomain.BaseDirectory\logs\crash.log`；绝不抛异常。
  - `MainUtils.GetLogsDirectory()` — 返回 `Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs")`。
  - log4net 全局属性 `LogDir` = `AppDomain.CurrentDomain.BaseDirectory`（以分隔符结尾）。

- [ ] **Step 1: 先写失败测试**

```csharp
// OperationGuidance_new.Tests/Utils/CrashReporterTests.cs
public class CrashReporterTests {
    [Fact]
    public void LogException_WritesStackTraceToCrashLog() {
        string marker = "crash-test-" + Guid.NewGuid().ToString("N");
        CrashReporter.LogException(new InvalidOperationException(marker), "unit-test");
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "crash.log");
        Assert.True(File.Exists(path));
        string text = File.ReadAllText(path);
        Assert.Contains(marker, text);
        Assert.Contains("unit-test", text);
        Assert.Contains("InvalidOperationException", text);
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter CrashReporterTests`
Expected: 编译失败（`CrashReporter` 不存在）

- [ ] **Step 3: 创建 `CrashReporter`**

```csharp
namespace OperationGuidance_new.Utils {
    public static class CrashReporter {
        private static readonly object FileLock = new();

        public static void Initialize() {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => {
                LogException(e.Exception, "UI-Thread");
                WidgetUtils.ShowErrorPopUp($"程序遇到未处理异常，已写入 crash.log。\n{e.Exception.Message}");
                Environment.Exit(1);
            };
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                LogException(e.ExceptionObject as Exception, "AppDomain");
            TaskScheduler.UnobservedTaskException += (_, e) => {
                LogException(e.Exception, "UnobservedTask");
                e.SetObserved();
            };
        }

        public static void LogException(Exception? ex, string source) { /* 见下 */ }
    }
}
```

`LogException` 的实现要求：
- `Directory.CreateDirectory(logsDir)`；`lock (FileLock)`；`File.AppendAllText(path, block, Encoding.UTF8)`。
- block 包含：时间、source、`Thread.CurrentThread.ManagedThreadId`、`Environment.Is64BitProcess`、`Environment.Version`、`ex?.ToString()`；`ex == null` 时写 `"(no exception object)"`。
- 整体 `try { ... } catch { }`，绝不抛出。

- [ ] **Step 4: 修改 `Program.cs`**

在 `Main` 的最开头（`using (Mutex ...)` 之前）加入：

```csharp
log4net.GlobalContext.Properties["LogDir"] = AppDomain.CurrentDomain.BaseDirectory;
Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs"));
```

在 `ApplicationConfiguration.Initialize()` 之后、`DependencyInjector.Initialize()` 之前加入 `CrashReporter.Initialize();`。
把 `catch (Exception e)` 里的 `throw e;` 改为 `throw;`。

- [ ] **Step 5: 修改 `App.config` 日志路径**

把：
```xml
<file value="logs\" />
```
改为：
```xml
<file type="log4net.Util.PatternString" value="%property{LogDir}logs/" />
```

- [ ] **Step 6: 统一日志目录**

`MainUtils` 新增：
```csharp
public static string GetLogsDirectory() =>
    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
```
`LogsCleanupUtils.CleanOldLogs` 的 `logsDir` 改为 `MainUtils.GetLogsDirectory()`。

- [ ] **Step 7: 新增 WER 与采样脚本**

`docs/diagnostics/enable-wer-localdumps.reg`：
```reg
Windows Registry Editor Version 5.00

[HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\OperationGuidance_new.exe]
"DumpFolder"="C:\\ProgramData\\OperationGuidance\\Crashes"
"DumpType"=dword:00000002
"DumpCount"=dword:0000000a
```
`docs/diagnostics/measure-gdi.ps1`：按进程名采样 `GetGuiResources(hProcess, 0)`（GDI 对象数）与 `WorkingSet64`，每 5 秒输出一行，供 30 分钟长稳观察。
`docs/diagnostics/README.md` 说明：管理员执行 reg、复现崩溃后到该目录取 `.dmp`；`measure-gdi.ps1` 用法与判读标准（30 分钟内 GDI 数与工作集应平稳）。

- [ ] **Step 8: 运行测试确认通过**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter CrashReporterTests`
Expected: PASS

- [ ] **Step 9: 构建**

Run: `dotnet build OperationGuidance_new/OperationGuidance_new.csproj`
Expected: Build succeeded

---

## Task 2: 确定性枚举崩溃与重复键

**Files:**
- Modify: `OperationGuidance_service/Utils/CommonUtils.cs`
- Modify: `OperationGuidance_new/Tasks/TaskInitializer.cs:36-64,199-207`
- Modify: `OperationGuidance_new/Views/AbstractViews/AWorkplaceContentPanel.cs:834-847`
- Test: `OperationGuidance_new.Tests/Utils/SafeRemoveWhereTests.cs`

**Interfaces:**
- Produces: `CommonUtils.SafeRemoveWhere<TKey, TValue>(Dictionary<TKey, TValue> dict, Func<TKey, bool> predicate)` — 先对 `Keys` 做快照，再删除；空字典/无匹配均安全。

- [ ] **Step 1: 写失败测试**

```csharp
[Fact]
public void SafeRemoveWhere_RemovesMatchingKeysWithoutInvalidOperation() {
    var dict = new Dictionary<int, string> { {1,"a"}, {2,"b"}, {3,"c"} };
    CommonUtils.SafeRemoveWhere(dict, k => k != 2);
    Assert.Equal(new[]{2}, dict.Keys);
}

[Fact]
public void SafeRemoveWhere_KeepsAllWhenNothingMatches() {
    var dict = new Dictionary<int, string> { {1,"a"}, {2,"b"} };
    CommonUtils.SafeRemoveWhere(dict, _ => false);
    Assert.Equal(2, dict.Count);
}
```

- [ ] **Step 2: 运行确认失败（方法不存在）**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter SafeRemoveWhereTests`
Expected: 编译失败

- [ ] **Step 3: 实现 `SafeRemoveWhere`**

```csharp
public static void SafeRemoveWhere<TKey, TValue>(
        Dictionary<TKey, TValue> dict, Func<TKey, bool> predicate) where TKey : notnull {
    foreach (TKey key in dict.Keys.Where(predicate).ToList()) {
        dict.Remove(key);
    }
}
```

- [ ] **Step 4: 修改 `TaskInitializer`**

- `toolMaps` / `armMaps` / `communicationMaps` / `serialPortMaps` 的 `.Add(...)` 改为索引器赋值（重复键时后者覆盖，避免 `ArgumentException`）：
  ```csharp
  toolMaps[workstation.tool_id.Value] = workstation.id;
  ```
- `:199-207` 的 `foreach (string key in MainUtils.IoBoxTasks.Keys)` 改为：
  ```csharp
  foreach (string key in MainUtils.IoBoxTasks.Keys.ToList()) { ... }
  ```
  （或调用 `SafeRemoveWhere`；二选一，保持同样删除条件。）

- [ ] **Step 5: 修改 `GetBarCodeMatchingRules`**

把 `:834-847` 的两段 `GetEnumerator()/MoveNext()/Remove` 替换为：
```csharp
CommonUtils.SafeRemoveWhere(_productBarCodeMatchingRules, id => !missionIds.Contains(id));
CommonUtils.SafeRemoveWhere(_partsBarCodeMatchingRules, id => !missionIds.Contains(id));
```

- [ ] **Step 6: 运行测试确认通过**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter SafeRemoveWhereTests`
Expected: PASS

---

## Task 3: GDI+ 所有权基座

**Files:**
- Modify: `CustomLibrary/Utils/WidgetUtils.cs`（新增 `ReplaceImage`）
- Modify: `CustomLibrary/Buttons/AbstractClasses/AbstractCustomImageTextButton.cs:11-21` 与 `Dispose(bool)`
- Modify: `OperationGuidance_new/Views/ReusableWidgets/AProductImageDisplayPanel.cs:22`
- Test: `OperationGuidance_new.Tests/Utils/ReplaceImageTests.cs`

**Interfaces:**
- Produces:
  - `WidgetUtils.ReplaceImage(Image? current, Image? replacement) : Image?` — 若引用不同则 Dispose `current`，返回 `replacement`。
  - `AbstractCustomImageTextButton.ImageShowing` setter 改为 `_imageShowing = WidgetUtils.ReplaceImage(_imageShowing, value);`
  - `AbstractCustomImageTextButton.Dispose(bool)` 在 `disposing` 时 `_imageShowing?.Dispose();`
  - `AProductImageDisplayPanel.ProductDefaultImageShowing` setter 同上。

**安全前提（已在审计中逐点核对）：** 这两个字段的全部赋值点都是 `WidgetUtils.ResizeImage(...)` 的新对象或 `null`，不存在别名或共享资源。

- [ ] **Step 1: 写失败测试**

```csharp
[Fact]
public void ReplaceImage_DisposesOldAndReturnsNew() {
    using var oldImage = new Bitmap(2, 2);
    using var newImage = new Bitmap(3, 3);
    Image? result = WidgetUtils.ReplaceImage(oldImage, newImage);
    Assert.Same(newImage, result);
    Assert.Throws<ArgumentException>(() => _ = oldImage.Width);
}

[Fact]
public void ReplaceImage_SameReference_DoesNotDispose() {
    using var image = new Bitmap(2, 2);
    Assert.Same(image, WidgetUtils.ReplaceImage(image, image));
    Assert.Equal(2, image.Width);
}

[Fact]
public void ReplaceImage_WithNull_DisposesOld() {
    var oldImage = new Bitmap(2, 2);
    Assert.Null(WidgetUtils.ReplaceImage(oldImage, null));
    Assert.Throws<ArgumentException>(() => _ = oldImage.Width);
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter ReplaceImageTests`
Expected: 编译失败

- [ ] **Step 3: 实现 `ReplaceImage` 与两个 setter**

`WidgetUtils`：
```csharp
public static Image? ReplaceImage(Image? current, Image? replacement) {
    if (!ReferenceEquals(current, replacement)) {
        current?.Dispose();
    }
    return replacement;
}
```
`AbstractCustomImageTextButton`：
```csharp
protected Image? ImageShowing {
    get => _imageShowing;
    set => _imageShowing = WidgetUtils.ReplaceImage(_imageShowing, value);
}
```
`AProductImageDisplayPanel`：
```csharp
protected Image? ProductDefaultImageShowing {
    get => _productDefaultImageShowing;
    set => _productDefaultImageShowing = WidgetUtils.ReplaceImage(_productDefaultImageShowing, value);
}
```

- [ ] **Step 4: 基类 Dispose 释放展示图**

在 `AbstractCustomImageTextButton` 增加：
```csharp
protected override void Dispose(bool disposing) {
    if (disposing) {
        _imageShowing?.Dispose();
        _imageShowing = null;
    }
    base.Dispose(disposing);
}
```
**不要**释放 `_icon`（可能是共享资源）。

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter ReplaceImageTests`
Expected: PASS

---

## Task 4: GDI+ 高频热点（DeviceBlock + 默认图缓存）

**Files:**
- Modify: `OperationGuidance_new/Views/SubViews/DeviceBlock.cs`
- Modify: `OperationGuidance_new/Views/ReusableWidgets/AProductImageDisplayPanel.cs`（新增 `GetDefaultImageShowing`）
- Modify: `OperationGuidance_new/Views/SubViews/ProductImageDisplayPanel.cs:25-34`
- Modify: `OperationGuidance_new/Views/MissionEditionView.cs:1977-1995`
- Modify: `OperationGuidance_new/Views/MissionEditionView_SCII.cs:2440-2470`
- Test: `OperationGuidance_new.Tests/Support/StaTestRunner.cs`
- Test: `OperationGuidance_new.Tests/Views/DeviceBlockStatusTests.cs`

**Interfaces:**
- Produces:
  - `DeviceBlock.ResetIconByStatus(DeviceStatus status)`：状态与上次相同则直接返回；否则切换缓存图标并重建 `ImageShowing`。
  - `AProductImageDisplayPanel.GetDefaultImageShowing(int side) : Image`：按边长缓存默认图展示对象；`side` 先 `Math.Max(1, side)`。

- [ ] **Step 1: 写 STA 测试辅助与失败测试**

```csharp
// Support/StaTestRunner.cs
public static class StaTestRunner {
    public static void Run(Action action) {
        Exception? error = null;
        var t = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw new AggregateException(error);
    }
}
```

```csharp
// Views/DeviceBlockStatusTests.cs
[Fact]
public void ResetIconByStatus_SameStatus_ReusesIconReference() {
    StaTestRunner.Run(() => {
        var block = new DeviceBlock(DeviceCategories.TOOL);
        block.ResetIconByStatus(DeviceStatus.NORMAL);
        Image? first = block.Icon;
        block.ResetIconByStatus(DeviceStatus.NORMAL);
        Assert.Same(first, block.Icon);
        block.Dispose();
    });
}

[Fact]
public void ResetIconByStatus_StatusChange_SwitchesIconReference() {
    StaTestRunner.Run(() => {
        var block = new DeviceBlock(DeviceCategories.TOOL);
        block.ResetIconByStatus(DeviceStatus.NORMAL);
        Image? normal = block.Icon;
        block.ResetIconByStatus(DeviceStatus.ERROR);
        Assert.NotSame(normal, block.Icon);
        block.Dispose();
    });
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter DeviceBlockStatusTests`
Expected: FAIL（第二次调用返回新对象 / `Icon` 引用不同）

- [ ] **Step 3: 改造 `DeviceBlock`**

字段：
```csharp
private Image? _iconNormal;
private Image? _iconError;
private Image? _iconEmpty;
private DeviceStatus? _currentStatus;
```
构造函数：只解码三次，缓存到三个字段，然后 `SetIcon(DeviceStatus.EMPTY)`。
```csharp
public void ResetIconByStatus(DeviceStatus status) {
    if (_currentStatus == status) return;
    SetIcon(status);
}

private void SetIcon(DeviceStatus status) {
    _currentStatus = status;
    Icon = status switch {
        DeviceStatus.NORMAL => _iconNormal,
        DeviceStatus.ERROR => _iconError,
        _ => _iconEmpty,
    };
    ResizeIconImage();
    Invalidate();
}

protected override void Dispose(bool disposing) {
    if (disposing) {
        _iconNormal?.Dispose();
        _iconError?.Dispose();
        _iconEmpty?.Dispose();
        _iconNormal = _iconError = _iconEmpty = null;
    }
    base.Dispose(disposing);
}
```
注意：`Icon` 不再每次新建；`ResizeIconImage()` 生成的 `ImageShowing` 由 Task 3 的基类 setter 负责释放旧值。

- [ ] **Step 4: 默认图按尺寸缓存**

`AProductImageDisplayPanel` 新增：
```csharp
protected Image GetDefaultImageShowing(int side) {
    side = Math.Max(1, side);
    if (_productDefaultImageShowing == null
        || _productDefaultImageShowing.Width != side
        || _productDefaultImageShowing.Height != side) {
        ProductDefaultImageShowing = WidgetUtils.ResizeImage(ProductDefaultImage, side, side);
    }
    return _productDefaultImageShowing!;
}
```
`ProductImageDisplayPanel.InvokePaint` 与 `LeftBottomContentPanel.InvokePaint` 改为：
```csharp
Image showing = GetDefaultImageShowing(newImageSide);
g.DrawImage(showing, ...);
```

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter DeviceBlockStatusTests`
Expected: PASS

- [ ] **Step 6: 人工视觉核对**

启动登录页→进入工作台：6 个设备块应分别显示空/正常/错误图标；状态切换后图标立即更新；尺寸变化后图标居中且比例不变。

---

## Task 5: GDI+ 其余派生图释放

**Files:**
- Modify: `CustomLibrary/PictureBoxes/PictureBoxGroup.cs:166-179`
- Modify: `OperationGuidance_new/Views/SubViews/ToolDetailFloatingForm.cs:33-46`
- Modify: `OperationGuidance_new/Views/SubViews/ArmDetailFloatingForm.cs`
- Modify: `OperationGuidance_new/Views/SubViews/CommunicationDetailFloatingForm.cs`
- Modify: `OperationGuidance_new/Views/SubViews/SerialPortDetailFloatingForm.cs`
- Modify: `CustomLibrary/Panels/CustomMainMenuPanel.cs:20-30`
- Modify: `CustomLibrary/ComboBoxes/CustomComboBox.cs:730-737`
- Modify: `CustomLibrary/DateTimePickers/CustomDatePicker.cs:142-146`
- Modify: `CustomLibrary/Buttons/DeletableButton.cs:17-51,94-100`
- Modify: `OperationGuidance_new/Views/SubViews/WorkingProcessPanel.cs:187-209`
- Modify: `OperationGuidance_new/Views/LoginView.cs:28`
- Modify: `OperationGuidance_new/Views/SubViews/SidePopUpForm.cs:156-179`
- Modify: `OperationGuidance_new/Views/WorkplaceMissionView.cs:272`
- Modify: `OperationGuidance_new/Views/WorkplaceMissionView_SCII.cs:993`
- Modify: `OperationGuidance_new/Views/WorkplaceMissionView_YF.cs:593`
- Modify: `OperationGuidance_new/Views/ReusableWidgets/ProductImageFile.cs:310-331`
- Modify: `OperationGuidance_new/Views/ReusableWidgets/MissionListPanel.cs:180-220`

**Interfaces:**
- Consumes: `WidgetUtils.ReplaceImage`（Task 3）。
- Produces: `WidgetUtils.ReplacePictureBoxImage(PictureBox box, Image? image)` — 引用不同则释放旧 `box.Image` 再赋值。

- [ ] **Step 1: 新增 `ReplacePictureBoxImage`**

```csharp
public static void ReplacePictureBoxImage(PictureBox box, Image? image) {
    if (ReferenceEquals(box.Image, image)) return;
    Image? old = box.Image;
    box.Image = image;
    old?.Dispose();
}
```

- [ ] **Step 2: 逐点替换（严格按清单）**

| 文件:行 | 改法 |
|---|---|
| `PictureBoxGroup.cs:169-178` | `using Image imageShowing = ...;` 包裹原 if/else 的赋值，`DrawImage` 后自动释放 |
| 4 个 FloatingForm `Paint` | `using Image icon = WidgetUtils.ResizeImage(...);` 再 `DrawImage` |
| `CustomMainMenuPanel.cs:26` | `_mainMenuLogoShowing = WidgetUtils.ReplaceImage(_mainMenuLogoShowing, WidgetUtils.ResizeImage(...));` |
| `CustomComboBox.cs:733-734` | 先保存 oldCollapse/oldExpand，赋新值，`SetIcon()` 后再 `oldCollapse?.Dispose(); oldExpand?.Dispose();`（`_iconShowing` 是别名，不能单独释放） |
| `CustomDatePicker.cs:145` | `_iconShowing = WidgetUtils.ReplaceImage(_iconShowing, ...)` |
| `DeletableButton.cs` | `OnMouseEnter` 用 `ReplaceImage`；`OnMouseLeave` 用 `ReplaceImage(..., null)`；`Dispose` 中 `_imageShowing?.Dispose()` |
| `WorkingProcessPanel.cs:205-207` | `_iconShowing = WidgetUtils.ReplaceImage(_iconShowing, ...)`；Dispose 中释放 `_iconShowing` 与 `_pictureBox.Image` |
| `LoginView.cs:28` | `BackShowing` setter：`if (!ReferenceEquals(_backShowing, value)) { _backShowing?.Dispose(); _backShowing = value; }` |
| `SidePopUpForm.cs:162,174` | `WidgetUtils.ReplacePictureBoxImage(SmallSideImage, imageTemp);` |
| `WorkplaceMissionView*.cs` 的条码图标 | `WidgetUtils.ReplacePictureBoxImage(_barCodePictureBox, WidgetUtils.ResizeImage(_barCodeImage, side, side));` |
| `ProductImageFile.cs:310-331` | `using Image? imageDisplay = GetDisplayImage();`，原逻辑不变 |
| `MissionListPanel.cs:180-220` | 记录 `bool owned = didResize \|\| side.rotate_angle != null;`；在 `BeginInvoke` 内 `block.CoverImage = image;` 之后 `if (owned) image.Dispose();`；若 `block.IsDisposed` 或取消，也要释放 owned 图 |

**不要改动**：`_mainMenuLogo`、`_iconExpand/_iconCollapse`、`CustomDatePicker._icon`、`_clockwiseIcon/_anticlockwiseIcon` 等来源字段。

- [ ] **Step 3: 构建 + 现有测试**

Run: `dotnet build OperationGuidance_new/OperationGuidance_new.csproj && dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj`
Expected: 全部通过

- [ ] **Step 4: 人工视觉核对清单**

逐项确认：主菜单 logo、折叠按钮、头像、下拉箭头、日期图标、删除按钮 hover/离开、工作流程旋转图标、登录背景、设备详情悬浮窗、侧边弹窗小图、条码图标、任务封面、产品图裁剪/缩放/旋转。
判据：显示内容、尺寸、位置与改动前一致；无空白、无闪烁、无 `ArgumentException`。

---

## Task 6: 线程安全（UI 封送 + 锁消息集合）

**Files:**
- Create: `OperationGuidance_new/Utils/ThreadSafeStringList.cs`
- Modify: `OperationGuidance_new/Views/AbstractViews/AWorkplaceContentPanel.cs:170-171,932-981,1756-1779`
- Test: `OperationGuidance_new.Tests/Utils/ThreadSafeStringListTests.cs`

**Interfaces:**
- Produces: `ThreadSafeStringList` — `Add(string)` / `Remove(string)` / `Contains(string?)` / `Count` / `Clear()` / `IEnumerable<string>`（枚举返回快照，保持插入顺序）。
- `AWorkplaceContentPanel.lockMsgs` / `informationMsgs` 字段类型改为 `ThreadSafeStringList`。

- [ ] **Step 1: 写失败测试**

```csharp
[Fact]
public void ConcurrentAddRemove_DoesNotThrow_AndSnapshotIsStable() {
    var list = new ThreadSafeStringList();
    Parallel.For(0, 2000, i => {
        list.Add("m" + (i % 10));
        if (i % 3 == 0) list.Remove("m" + (i % 10));
        if (i % 50 == 0) _ = list.ToList();
    });
    Assert.InRange(list.Count, 0, 10);
}

[Fact]
public void Enumeration_PreservesInsertionOrder() {
    var list = new ThreadSafeStringList();
    list.Add("a"); list.Add("b"); list.Add("c");
    Assert.Equal(new[]{"a","b","c"}, list.ToList());
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter ThreadSafeStringListTests`
Expected: 编译失败

- [ ] **Step 3: 实现 `ThreadSafeStringList`**

用 `lock` + `List<string>`；`GetEnumerator()` 返回 `new List<string>(_items).GetEnumerator()`。`Add` 内部去重以保持原 `Contains` 判断后的行为。

- [ ] **Step 4: 替换字段与读取点**

- `protected List<String> lockMsgs = new();` → `protected readonly ThreadSafeStringList lockMsgs = new();`
- `informationMsgs` 同理。
- `Add/Remove/Contains/Clear/Count/string.Join` 调用保持不变（接口兼容）。

- [ ] **Step 5: `CheckDeviceConnections` 封送 UI**

把 `Check<T>` 拆成"后台只算状态"与"UI 线程只应用"两步：

```csharp
private async void CheckDeviceConnections() {
    await Task.Run(async () => {
        while (!IsDisposed) {
            try {
                if (Visible) {
                    foreach (DeviceBlock block in _deviceBlocks) {
                        (DeviceStatus status, bool? connected) = EvaluateBlock(block);
                        if (IsDisposed || !IsHandleCreated) continue;
                        BeginInvoke(() => {
                            if (block.IsDisposed || block.Parent == null) return;
                            block.ResetIconByStatus(status);
                            if (connected.HasValue) ApplyConnectionMsg(connected.Value);
                        });
                    }
                }
            } catch (Exception ex) {
                MainUtils.Error(logger, $"CheckDeviceConnections error: {ex}");
            }
            await Task.Delay(_checkDevicesConnectionDelay);
        }
    });
}
```
`EvaluateBlock` 只读任务集合与 `WorkplaceCheckConnection()`，不碰控件；`ApplyConnectionMsg` 在 UI 线程执行 `AddLockMsg/RemoveLockMsg`。
**不要**在后台线程调用 `block.ResetIconByStatus`、`AddLockMsg`、`RemoveLockMsg`。

- [ ] **Step 6: 运行测试确认通过**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj --filter ThreadSafeStringListTests`
Expected: PASS

- [ ] **Step 7: 临时开启跨线程检查验证**

在本地调试时设置 `Control.CheckForIllegalCrossThreadCalls = true`（临时，不提交），运行 30 分钟设备状态轮询，确认无 `InvalidOperationException: cross-thread`。

---

## Task 7: 后台循环与 async void 兜底

**Files:**
- Modify: `OperationGuidance_new/Tasks/TaskInitializer.cs:28-296`
- Modify: `OperationGuidance_new/Views/AbstractViews/AWorkplaceContentPanel.cs:794-851,1264-1307,2898-2919,2930-2935`
- Modify: `OperationGuidance_new/Views/LoginView.cs:54-100`
- Modify: `OperationGuidance_new/Tasks/CommunicationTask.cs:110-120`
- Modify: `OperationGuidance_new/Tasks/SerialPortTask.cs:81-91`
- Modify: `OperationGuidance_new/Views/WorkplaceMissionView_SCII.cs:652-730`（`DelayedReconcileTodayData` / `DelayedRefreshTodayData`）

**Interfaces:**
- Consumes: `MainUtils.Error(logger, message)`（已有）。
- 目标：长驻循环不因单次异常退出；崩溃可见（crash.log）。

- [ ] **Step 1: `TaskCheckingLoop` 兜底**

将 `while (true) { ... }` 的循环体整体包进 `try { ... } catch (Exception ex) { MainUtils.Error(logger, $"...{ex}"); }`，并把 `await Task.Delay(LoopingDelay)` 放在 try/catch 之后（保证异常后仍延迟）。
局部函数 `Reconnect` 的 `Task.Run` 体内加 try/catch + Error 日志。

- [ ] **Step 2: `GetBarCodeMatchingRules` 兜底**

`await Task.Run(() => { ... })` 整体包 `try/catch`，`catch` 记录 `MainUtils.Error(logger, ...)`；`finally { _barcodeRelatedDone = true; }`（避免 USB 扫码等待循环永久卡住）。

- [ ] **Step 3: `ActivateMission` 兜底**

外层包 `try/catch`：
```csharp
catch (Exception ex) {
    logger.Error($"ActivateMission failed: {ex}", ex);
    _isActivating = false;
    WidgetUtils.ShowErrorPopUp($"激活任务失败：{ex.Message}");
    _ = TerminateMission(WorkplaceProcessStatus.UNACTIVATED);
}
```

- [ ] **Step 4: `OnHandleCreated` / `OnMissionCompleted.Wait()` 兜底**

- `OnHandleCreated` 外层 `await Task.Run(...)` 加 try/catch Error。
- `OnHandleDestroyed` 中 `OnMissionCompleted(...).Wait();` 改为：
  ```csharp
  try { OnMissionCompleted(WorkplaceProcessStatus.FINISHED_NG).GetAwaiter().GetResult(); }
  catch (Exception ex) { logger.Error($"Export on destroy failed: {ex}", ex); }
  ```

- [ ] **Step 5: `LoginView.ShowLoginForm` 与设备 Connect 兜底**

- `ShowLoginForm` 整体 try/catch，catch 记录 Fatal。
- `CommunicationTask.Connect` / `SerialPortTask.Connect` 的 `while` 循环体包 try/catch（记录 Error + `await Task.Delay`），避免 `PingHost`/参数异常导致 `async void` 崩溃。

- [ ] **Step 6: SCII 延迟任务兜底**

`DelayedReconcileTodayData` / `DelayedRefreshTodayData` 整体 try/catch + Error 日志；`finally` 中恢复必要的标志位（若存在）。

- [ ] **Step 7: 构建 + 全量测试**

Run: `dotnet build OperationGuidance_new/OperationGuidance_new.csproj && dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj`
Expected: 全部通过

---

## Task 8: 全量验证与单 commit 交付

**Files:**
- Verify only; no new production code.

- [ ] **Step 1: 构建**

Run: `dotnet build OperationGuidance_new/OperationGuidance_new.csproj`
Expected: `Build succeeded`，0 errors。

- [ ] **Step 2: 测试**

Run: `dotnet test OperationGuidance_new.Tests/OperationGuidance_new.Tests.csproj`
Expected: 全部 PASS。

- [ ] **Step 3: 崩溃取证演练**

1. 本地运行程序。
2. 在 UI 事件中临时抛一个异常（验证后删除该临时改动）。
3. 确认 `bin\...\logs\crash.log` 有完整堆栈，且弹出错误提示。
4. 确认 `logs\yyyy-MM-dd.log` 位于 exe 同级目录（而不是当前工作目录）。

- [ ] **Step 4: GDI 长稳采样**

运行 `docs/diagnostics/measure-gdi.ps1` 至少 30 分钟；判据：GDI 对象数与工作集不呈单调上升。

- [ ] **Step 5: 视觉回归**

按 Task 4 Step 6 与 Task 5 Step 4 的清单逐项确认；对比改动前后截图，图像内容/尺寸/位置一致。

- [ ] **Step 6: 单 commit 交付（不执行 commit）**

- 运行 `git status --short`，确认所有改动都在工作区、没有中间提交。
- 把以下建议提交信息交给用户，由用户手动执行一次提交：
  ```
  fix: harden crash diagnostics and GDI+ resource ownership
  ```
- **不要执行 `git commit`**；按用户全局规则，提交必须由用户手动触发。

---

## Self-Review

**Spec coverage**
- Spec §2 结论 1（无全局兜底）→ Task 1
- 结论 2（跨线程 UI/GDI）→ Task 6
- 结论 3（派生图泄漏）→ Task 3 / 4 / 5
- 结论 4（后台循环 + 枚举）→ Task 2 / 7
- 结论 5（日志路径）→ Task 1
- 结论 6（非线程安全集合）→ Task 6
- 发布架构 x86 / MySQL 5.7 → Global Constraints（无改动）

**Step scan**
- 每个任务都有可执行的验证命令或人工判据；无 TBD。
- Task 5 是唯一跨多文件的机械替换任务，已逐文件列出改法与"不要改动"清单。

**Type consistency**
- `ReplaceImage(Image?, Image?) : Image?`
- `ReplacePictureBoxImage(PictureBox, Image?) : void`
- `SafeRemoveWhere<TKey,TValue>(Dictionary<TKey,TValue>, Func<TKey,bool>) : void`
- `ThreadSafeStringList` 的 `Add/Remove/Contains/Count/Clear/IEnumerable<string>`
- `GetDefaultImageShowing(int) : Image`
以上签名在后续任务中一致引用。

**Review Focus coverage**
1. 共享/缓存图误释放 → Task 3 安全前提 + Task 5 禁止清单 + 视觉回归
2. DeviceBlock 状态去重 → Task 4 两个 STA 测试
3. 封送不完整 / BeginInvoke 抛异常 → Task 6 `IsDisposed/IsHandleCreated/block.IsDisposed` 守卫
4. 异常处理器自身失败 → Task 1 `LogException` 全 try/catch + 单测
5. 枚举清理范围 → Task 2 两个 `SafeRemoveWhere` 测试
6. 后台循环吞异常 → Task 7 日志 + 重连逻辑保持
7. 日志路径 → Task 1 单测 + Step 3 演练

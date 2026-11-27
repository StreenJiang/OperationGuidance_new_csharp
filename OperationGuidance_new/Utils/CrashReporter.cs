using System.Text;
using CustomLibrary.Utils;
using log4net;

namespace OperationGuidance_new.Utils {
    /// <summary>
    /// 全局异常兜底与崩溃取证。
    /// 目标：任何未处理异常都必须留下 crash.log，而不是让进程静默消失。
    /// </summary>
    public static class CrashReporter {
        private static readonly object FileLock = new();

        public static void Initialize() {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e) {
            LogException(e.Exception, "UI-Thread");
            try {
                WidgetUtils.ShowErrorPopUp($"程序遇到未处理异常，已写入 crash.log：\n{e.Exception.Message}");
            } catch {
                // 弹窗失败也不能再抛
            }
            Environment.Exit(1);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e) {
            LogException(e.ExceptionObject as Exception, "AppDomain");
        }

        private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e) {
            LogException(e.Exception, "UnobservedTask");
            e.SetObserved();
        }

        /// <summary>
        /// 线程安全地追加一条崩溃记录。绝不抛异常。
        /// </summary>
        public static void LogException(Exception? ex, string source) {
            try {
                string logsDir = MainUtils.GetLogsDirectory();
                Directory.CreateDirectory(logsDir);
                string path = Path.Combine(logsDir, "crash.log");

                StringBuilder sb = new();
                sb.AppendLine("==================== CRASH ====================");
                sb.AppendLine($"Time     : {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}");
                sb.AppendLine($"Source   : {source}");
                sb.AppendLine($"Thread   : {Thread.CurrentThread.ManagedThreadId} ({Thread.CurrentThread.Name})");
                sb.AppendLine($"Process  : {Environment.ProcessId}, 64bit={Environment.Is64BitProcess}, Runtime={Environment.Version}");
                sb.AppendLine($"Memory   : workingSet={Environment.WorkingSet}");
                sb.AppendLine("Exception:");
                sb.AppendLine(ex?.ToString() ?? "(no exception object)");
                sb.AppendLine();

                lock (FileLock) {
                    File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
                }
            } catch {
                // 崩溃记录失败时不能再次抛出
            }

            try {
                LogManager.GetLogger(typeof(CrashReporter)).Fatal($"[{source}]", ex);
            } catch {
                // log4net 配置损坏时忽略
            }
        }
    }
}

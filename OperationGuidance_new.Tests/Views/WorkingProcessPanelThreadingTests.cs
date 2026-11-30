using System.Reflection;
using OperationGuidance_new.Constants;
using OperationGuidance_new.Tests.Support;
using OperationGuidance_new.Views.SubViews;
using Xunit;

namespace OperationGuidance_new.Tests.Views {
    public class WorkingProcessPanelThreadingTests {
        [Fact]
        public void InvokeResizing_FromBackgroundThread_MarshalsToUiThread() {
            StaTestRunner.Run(() => {
                using WorkingProcessPanel panel = new() {
                    Size = new Size(200, 200),
                };
                // 创建控件句柄，使 InvokeRequired 能正确判断线程归属
                _ = panel.Handle;

                MethodInfo invokeResizing = typeof(WorkingProcessPanel)
                    .GetMethod("InvokeResizing", BindingFlags.Instance | BindingFlags.NonPublic)!;
                FieldInfo iconShowing = typeof(WorkingProcessPanel)
                    .GetField("_iconShowing", BindingFlags.Instance | BindingFlags.NonPublic)!;

                invokeResizing.Invoke(panel, null);
                Image first = (Image) iconShowing.GetValue(panel)!;
                Assert.NotNull(first);

                // 后台线程调用：必须封送回 UI 线程，不能原地替换并释放图片
                Exception? backgroundError = null;
                Thread worker = new(() => {
                    try {
                        invokeResizing.Invoke(panel, null);
                    } catch (Exception ex) {
                        backgroundError = ex;
                    }
                });
                worker.Start();
                worker.Join();

                Assert.Null(backgroundError);
                Assert.Same(first, iconShowing.GetValue(panel));

                // 泵送消息后，替换发生在 UI 线程，旧图被释放
                for (int i = 0; i < 20 && ReferenceEquals(iconShowing.GetValue(panel), first); i++) {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }

                Assert.NotSame(first, iconShowing.GetValue(panel));
                Assert.Throws<ArgumentException>(() => _ = first.Width);
            });
        }

        [Fact]
        public void SameMode_DoesNotRebuildIcon() {
            StaTestRunner.Run(() => {
                using WorkingProcessPanel panel = new() {
                    Size = new Size(200, 200),
                };
                _ = panel.Handle;

                FieldInfo iconShowing = typeof(WorkingProcessPanel)
                    .GetField("_iconShowing", BindingFlags.Instance | BindingFlags.NonPublic)!;

                panel.TightenOrLoosen = TightenOrLoosen.TIGHTENING;
                Application.DoEvents();
                Image first = (Image) iconShowing.GetValue(panel)!;

                panel.TightenOrLoosen = TightenOrLoosen.TIGHTENING;
                Application.DoEvents();

                Assert.Same(first, iconShowing.GetValue(panel));
            });
        }
    }
}

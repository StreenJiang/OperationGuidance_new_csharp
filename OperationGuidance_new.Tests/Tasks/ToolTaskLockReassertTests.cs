using OperationGuidance_new.Constants;
using Xunit;

namespace OperationGuidance_new.Tests.Tasks;

/// <summary>
/// X7 锁状态失步修复：
/// - 根因层：结果帧后的控制器忙碌窗口内不下发锁/解锁命令；
/// - 兜底层：X7 无锁反馈，按期望状态周期补发，避免一次丢失后永久停留在锁定。
/// </summary>
public class ToolTaskLockReassertTests
{
    private static TestableToolTask CreateX7Task(int quietWindowMs = 300, int reassertIntervalMs = 100)
    {
        var t = new TestableToolTask(DeviceType_Tool.SudongX7);
        t.PSetQuietWindowMs = quietWindowMs;
        t.LockStateReassertIntervalMs = reassertIntervalMs;
        return t;
    }

    // ==================== 根因层：忙碌窗口内不下发 ====================

    [Fact]
    public void ForceSendLock_DuringRundownBusyWindow_IsDeferred()
    {
        var t = CreateX7Task();
        t.SetLastRundownForTest(t.NowForTest); // 刚收到结果帧

        t.ForceSendLock();

        Assert.Equal(0, t.SentCount);
        Assert.False(t.LockedField); // 不再乐观置位
        Assert.Equal("None", t.PendingLockCommandName);
    }

    [Fact]
    public void SendUnlock_DuringRundownBusyWindow_IsDeferredAndKeepsLockedState()
    {
        var t = CreateX7Task();
        t.SimulateLockResponse(true); // 软件认为已锁
        t.SetLastRundownForTest(t.NowForTest);

        t.SendUnlock();

        Assert.Equal(0, t.SentCount);
        Assert.True(t.LockedField);
        Assert.Equal("None", t.PendingLockCommandName);
    }

    [Fact]
    public void SendLock_AfterBusyWindow_IsSentAndMarksLocked()
    {
        var t = CreateX7Task();
        t.SetLastRundownForTest(t.NowForTest - 5000);

        t.SendLock();

        Assert.Equal(2, t.SentCount); // X7 双发
        Assert.True(t.LockedField);
    }

    [Fact]
    public void SendUnlock_AfterBusyWindow_IsSentAndMarksUnlocked()
    {
        var t = CreateX7Task();
        t.SimulateLockResponse(true);
        t.SetLastRundownForTest(t.NowForTest - 5000);

        t.SendUnlock();

        Assert.Equal(2, t.SentCount);
        Assert.False(t.LockedField);
    }

    // ==================== 兜底层：期望状态周期补发 ====================

    [Fact]
    public void SendUnlock_WhenAlreadyUnlocked_ReassertsAfterQuietWindow()
    {
        var t = CreateX7Task();
        // 软件认为解锁（_locked=false），但枪可能仍停留在锁定
        t.SetLastRundownForTest(t.NowForTest - 5000);

        t.SendUnlock();

        Assert.Equal(2, t.SentCount); // 补发一次解锁
        Assert.False(t.LockedField);
    }

    [Fact]
    public void SendLock_WhenAlreadyLocked_Reasserts()
    {
        var t = CreateX7Task();
        t.SimulateLockResponse(true);
        t.SetLastRundownForTest(t.NowForTest - 5000);

        t.SendLock();

        Assert.Equal(2, t.SentCount);
        Assert.True(t.LockedField);
    }

    [Fact]
    public void Reassert_IsThrottled()
    {
        var t = CreateX7Task(quietWindowMs: 10, reassertIntervalMs: 10000);
        t.SetLastRundownForTest(t.NowForTest - 5000);

        t.SendUnlock();
        Assert.Equal(2, t.SentCount);

        Thread.Sleep(100); // 已过静默窗口，但仍在补发间隔内
        t.SendUnlock();
        Assert.Equal(2, t.SentCount);
    }

    [Fact]
    public void Reassert_FiresAgainAfterIntervalElapsed()
    {
        var t = CreateX7Task(quietWindowMs: 10, reassertIntervalMs: 50);
        t.SetLastRundownForTest(t.NowForTest - 5000);

        t.SendUnlock();
        Assert.Equal(2, t.SentCount);

        Thread.Sleep(100);
        t.SendUnlock();
        Assert.Equal(4, t.SentCount);
    }

    [Fact]
    public void Reassert_DoesNotFireWhilePSetInFlight()
    {
        var t = CreateX7Task();
        t.SetLastRundownForTest(t.NowForTest - 5000);
        t.SetSendingPSetForTest(2);

        t.SendUnlock();

        Assert.Equal(0, t.SentCount);
    }

    [Fact]
    public void Reassert_DoesNotFireDuringBusyWindow()
    {
        var t = CreateX7Task();
        t.SetLastRundownForTest(t.NowForTest); // busy

        t.SendUnlock(); // _locked=false + busy → 跳过（不是补发）

        Assert.Equal(0, t.SentCount);
    }

    // ==================== 回退：窗口关闭时保持旧行为 ====================

    [Fact]
    public void QuietWindowDisabled_KeepsLegacyBehavior()
    {
        var t = new TestableToolTask(DeviceType_Tool.SudongX7) { PSetQuietWindowMs = 0 };
        t.SetLastRundownForTest(t.NowForTest); // 即使刚收到结果

        t.ForceSendLock(); // 旧行为：立即发送并乐观置位
        Assert.Equal(2, t.SentCount);
        Assert.True(t.LockedField);

        t.SendUnlock(); // _locked=true → 正常解锁
        Assert.Equal(4, t.SentCount);
        Assert.False(t.LockedField);

        t.SendUnlock(); // 旧行为：已解锁 → 跳过，不做补发
        Assert.Equal(4, t.SentCount);
    }

    // ==================== 集成：真实 X7 帧 + 静默窗口 ====================

    [Fact]
    public async Task X7_NoLockUnlockInsideBusyWindow_ThenReassertArrives()
    {
        using var server = new MockSudongX7Server { BusyAfterRundownMs = 400 };
        server.Start();
        var task = await ToolTaskTestHarness.ConnectX7Async(server);
        try {
            await ToolTaskTestHarness.WaitForConnectSettledAsync(task);
            task.PSetQuietWindowMs = 400;
            task.LockStateReassertIntervalMs = 100;
            int baseline = server.LockUnlockCount;

            await server.PushRundownResultAsync();
            await ToolTaskTestHarness.WaitForRundownNotedAsync(task);

            task.ForceSendLock();
            task.SendUnlock();
            await Task.Delay(150);
            Assert.Equal(baseline, server.LockUnlockCount); // 忙碌窗口内不发任何锁/解锁帧

            // 窗口过去后，期望状态（解锁）应被补发到设备
            await MockPF6000Server.WaitUntilAsync(() => {
                task.SendUnlock();
                return server.LockUnlockCount >= baseline + 2;
            }, 3000);
            Assert.True(server.LockUnlockCount >= baseline + 2);
        } finally {
            task.CloseConnection();
        }
    }

    [Fact]
    public async Task X7_QuietWindowDisabled_SendsLockImmediatelyAfterRundown()
    {
        using var server = new MockSudongX7Server();
        server.Start();
        var task = await ToolTaskTestHarness.ConnectX7Async(server);
        try {
            await ToolTaskTestHarness.WaitForConnectSettledAsync(task);
            task.PSetQuietWindowMs = 0;
            int baseline = server.LockUnlockCount;

            await server.PushRundownResultAsync();
            await ToolTaskTestHarness.WaitForRundownNotedAsync(task);

            task.ForceSendLock();

            await MockPF6000Server.WaitUntilAsync(
                () => server.LockUnlockCount >= baseline + 2, 2000);
            Assert.True(server.LockUnlockCount >= baseline + 2);
        } finally {
            task.CloseConnection();
        }
    }
}

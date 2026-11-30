using TaskManagerBackend.Models;
using TaskStatus = TaskManagerBackend.Models.TaskStatus;

namespace backend.Tests;

[TestClass]
public sealed class TaskLifecycleTests
{
    // Every from/to pair: null code means the transition is allowed.
    [TestMethod]
    [DataRow(TaskStatus.TODO, TaskStatus.TODO, null)]
    [DataRow(TaskStatus.TODO, TaskStatus.IN_PROGRESS, null)]
    [DataRow(TaskStatus.TODO, TaskStatus.DONE, TaskLifecycle.InvalidTransition)]
    [DataRow(TaskStatus.IN_PROGRESS, TaskStatus.TODO, TaskLifecycle.InvalidTransition)]
    [DataRow(TaskStatus.IN_PROGRESS, TaskStatus.IN_PROGRESS, null)]
    [DataRow(TaskStatus.IN_PROGRESS, TaskStatus.DONE, null)]
    [DataRow(TaskStatus.DONE, TaskStatus.TODO, TaskLifecycle.TaskLocked)]
    [DataRow(TaskStatus.DONE, TaskStatus.IN_PROGRESS, TaskLifecycle.TaskLocked)]
    [DataRow(TaskStatus.DONE, TaskStatus.DONE, TaskLifecycle.TaskLocked)]
    public void CheckTransition_CoversEveryPair(TaskStatus from, TaskStatus to, string? expectedCode)
    {
        var violation = TaskLifecycle.CheckTransition(from, to);

        Assert.AreEqual(expectedCode, violation?.Code);
        Assert.AreEqual(expectedCode is null, TaskLifecycle.CanTransition(from, to));
    }

    [TestMethod]
    [DataRow(TaskStatus.TODO, null)]
    [DataRow(TaskStatus.IN_PROGRESS, TaskLifecycle.InvalidInitialStatus)]
    [DataRow(TaskStatus.DONE, TaskLifecycle.InvalidInitialStatus)]
    public void CheckCreate_OnlyAllowsTodo(TaskStatus requested, string? expectedCode)
    {
        Assert.AreEqual(expectedCode, TaskLifecycle.CheckCreate(requested)?.Code);
    }

    [TestMethod]
    public void Violation_DescribesTheRejectedMove()
    {
        var violation = TaskLifecycle.CheckTransition(TaskStatus.TODO, TaskStatus.DONE);

        Assert.IsNotNull(violation);
        Assert.AreEqual(TaskStatus.TODO, violation.From);
        Assert.AreEqual(TaskStatus.DONE, violation.To);
        Assert.AreEqual("Status can only move from TODO to IN_PROGRESS, not to DONE.", violation.Detail);
    }
}

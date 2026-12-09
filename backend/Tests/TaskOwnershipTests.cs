using TaskManagerBackend.Auth;
using TaskManagerBackend.Models;

namespace backend.Tests;

[TestClass]
public sealed class TaskOwnershipTests
{
    [TestMethod]
    public void Owner_HasNoViolation()
    {
        var task = new TaskItem { Id = 7, OwnerId = "alice" };

        Assert.IsTrue(TaskOwnership.IsOwner(task, "alice"));
        Assert.IsNull(TaskOwnership.Check(task, "alice"));
    }

    [TestMethod]
    public void OtherUser_GetsNotTaskOwner()
    {
        var task = new TaskItem { Id = 7, OwnerId = "alice" };

        var violation = TaskOwnership.Check(task, "bob");

        Assert.IsNotNull(violation);
        Assert.AreEqual(TaskOwnership.NotTaskOwner, violation.Code);
        Assert.AreEqual(7, violation.Id);
    }

    [TestMethod]
    public void UserIds_AreCaseSensitive()
    {
        var task = new TaskItem { OwnerId = "alice" };

        Assert.IsFalse(TaskOwnership.IsOwner(task, "Alice"));
    }

    [TestMethod]
    public void TaskWithoutOwner_BelongsToNobody()
    {
        Assert.IsFalse(TaskOwnership.IsOwner(new TaskItem(), ""));
    }
}

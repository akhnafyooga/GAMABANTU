using GAMABANTU.Shared;

namespace GAMABANTU.Client.Services;

public static class TaskGuides
{
    /// <summary>The step guide of a task, for the person who is signed in.</summary>
    public static TaskGuide GuideFor(this IMarketplaceService market, TaskItem task)
    {
        var isRequester = task.RequesterId == IMarketplaceService.Me;
        var otherId = isRequester ? task.TaskerId : task.RequesterId;
        return TaskGuide.For(task, isRequester, otherId is null ? "the Tasker" : market.PersonOf(otherId).FirstName);
    }
}

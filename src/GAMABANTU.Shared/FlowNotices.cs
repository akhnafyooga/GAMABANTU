namespace GAMABANTU.Shared;

/// <summary>The notification each person gets when someone else, support or a clock moves a task.</summary>
public static class FlowNotices
{
    /// <param name="other">The first name of the other person on the task, seen from the reader.</param>
    public static (string Text, NoticeKind Kind)? For(FlowAction action, TaskItem t, bool toRequester, string other)
    {
        var task = $"“{t.Title}”";
        var price = Fmt.Rp(t.Price);
        var back = toRequester ? $"{price} goes back to you." : $"{other} gets the money back.";
        var why = t.SupportNote.Length > 0 ? $" Their reason: “{t.SupportNote}”" : "";
        return action switch
        {
            FlowAction.Claim => ($"{other} claimed {task}. Pay {price} so {other} can start.", NoticeKind.Claim),
            FlowAction.GiveBack => ($"{other} can’t do {task}. Other Taskers can claim it now.", NoticeKind.Claim),
            FlowAction.AskOther => ($"{other} chose to look for another Tasker for {task}. You can find other jobs.", NoticeKind.Claim),
            FlowAction.Cancel => ($"{other} cancelled {task}. You can find other jobs.", NoticeKind.Claim),
            FlowAction.Pay => ($"{other} paid {price} for {task}. You can start.", NoticeKind.Payment),
            FlowAction.Arrive => ($"{other} is here for {task}. The arrival code was right.", NoticeKind.Info),
            FlowAction.NobodyHere => ($"{other} is at the place for {task}, but nobody is there. Answer within 30 minutes.", NoticeKind.Support),
            FlowAction.ImHere => ($"{other} is coming to you for {task}.", NoticeKind.Info),
            FlowAction.Done => ($"{other} finished {task}. Look at the work, then confirm the job is done.", NoticeKind.Proof),
            FlowAction.GiveUp => ($"{other} can’t do {task} any more. {back}", NoticeKind.Payment),
            FlowAction.AskCancel => ($"{other} wants to cancel {task}. Answer within 24 hours.", NoticeKind.Support),
            FlowAction.KeepTask => ($"{other} doesn’t want to cancel {task} any more. You can continue.", NoticeKind.Info),
            FlowAction.AgreeCancel => ($"{other} agreed to cancel {task}. {back}", NoticeKind.Payment),
            FlowAction.RefundLate => ($"{other} cancelled {task} because it was late. {back}", NoticeKind.Payment),
            FlowAction.MoreTime => ($"{other} gave you more time for {task}: until {Fmt.Date(t.NeededBy!.Value)}.", NoticeKind.Info),
            FlowAction.Confirm => ($"{other} confirmed {task}. {price} is in your earnings.", NoticeKind.Payout),
            FlowAction.AskFix => ($"{other} asked for a fix on {task}. Answer within 2 days.", NoticeKind.Proof),
            FlowAction.Report when t.Status == JobStatus.OnHold => ($"{other} reported a problem with {task}. Support is checking it.", NoticeKind.Support),
            FlowAction.Solved => ($"{other} says the problem with {task} is solved. The job continues.", NoticeKind.Support),
            FlowAction.SupportContinue => ($"Support checked {task}. The job continues.{why}", NoticeKind.Support),
            FlowAction.SupportRefund => ($"Support decided about {task}. {back}{why}", NoticeKind.Support),
            FlowAction.SupportPay => ($"Support decided about {task}. {price} goes to {(toRequester ? other : "you")}.{why}", NoticeKind.Support),
            FlowAction.NobodyClaimed => ($"Nobody claimed {task} in time, so it’s closed. You can post it again.", NoticeKind.Claim),
            FlowAction.NotPaid => ($"{task} wasn’t paid in time, so it’s cancelled.", NoticeKind.Payment),
            FlowAction.NoAnswerAtDoor => ($"{(toRequester ? "You" : other)} didn’t answer in 30 minutes. Support is checking {task}.", NoticeKind.Support),
            FlowAction.CancelUnanswered => ($"{(toRequester ? other : "You")} didn’t answer, so {task} is cancelled. {back}", NoticeKind.Payment),
            FlowAction.FixUnanswered => ($"There was no fix for {task} in 2 days. Support is checking it.", NoticeKind.Support),
            FlowAction.NotConfirmed => ($"{task} was confirmed by itself after 3 days. {price} goes to {(toRequester ? other : "you")}.", NoticeKind.Payout),
            FlowAction.NeverDone => ($"{task} wasn’t finished in time, so it’s cancelled. {back}", NoticeKind.Payment),
            FlowAction.SupportLate => ($"The problem with {task} wasn’t solved in 7 days. {back}", NoticeKind.Support),
            _ => null,
        };
    }

    /// <summary>Sent once per step to the person whose turn it is.</summary>
    public static (string Text, NoticeKind Kind)? Reminder(TaskItem t, string other) => t.Status switch
    {
        JobStatus.AwaitingPayment => ($"{other} is still waiting. Pay for “{t.Title}” or it will be cancelled.", NoticeKind.Payment),
        JobStatus.Checking => ($"Look at {other}’s work for “{t.Title}”. Tomorrow it’s confirmed for you.", NoticeKind.Proof),
        JobStatus.InProgress => ($"{other} is late with “{t.Title}”. You can take your money back or give more time.", NoticeKind.Support),
        _ => null,
    };
}

using FocusUp.Domain.Enums;
using System;

namespace FocusUp.Domain.Models;

public class XpEvent : BaseModel
{
    public int UserId { get; }
    public int? TaskId { get; }
    public int Amount { get; }
    public RewardReason Reason { get; }

    public XpEvent()
    {
    }

    public XpEvent(int userId, int amount, RewardReason reason, int? taskId = null)
    {
        UserId = userId;
        TaskId = taskId;
        Amount = amount;
        Reason = reason;
    }

    public override bool ValidateData()
    {
        return
            !int.IsNegative(UserId) &&
            !int.IsNegative(Amount);
    }
}

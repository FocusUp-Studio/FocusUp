using FocusUp.Application.Strategies;
using FocusUp.Application.Strategies.Interfaces;
using FocusUp.Domain.Enums;
using System;

namespace FocusUp.Application.Strategies;

public class ComebackAfterBreakBadgeRule : IBadgeRule
{
    private readonly BadgeRuleType _ruleType = BadgeRuleType.comeback_after_break;

    private readonly TimeProvider _timeProvider;

    public ComebackAfterBreakBadgeRule(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public bool IsUnlocked(BadgeContext context, Badge badge)
    {
        if (context.Stats.LastActiveAt == null) return false;

        int gap = (_timeProvider.GetLocalNow().Date - context.Stats.LastActiveAt.Value.Date).Days;
        return gap >= badge.RuleValue;
    }

    public BadgeRuleType GetRuleType() => _ruleType;
}

using FocusUp.Domain.Enums;

namespace FocusUp.Application.DTOs;

public record LoginResponse(string Token);
public record RefreshResponse(string NewAccessToken);
public record MessageResponse(string Message);
public record CategoryDetailResponse(string Name, string Color);
public record BadgeDetailResponse(int Id, string Name, string Description, BadgeRuleType RuleType, int RuleValue,
    BadgeRarity Rarity, string PrimaryColor, string SecondaryColor, DateTime CreatedAt, bool HasBadge);
public record TaskUpdateResponse(string Title, string Description, TaskDifficultyType Difficulty, int DurationMin,
    int? CategoryId, DateTime? DueDate, Domain.Enums.TaskStatus Status);
public record DashboardResponse(int TotalXp, int TasksDone, int TasksOpen, int StreakCount, int BestStreak,
    int TotalTimeMin, List<TaskLog> LastCompletedTasks, int Level, int XpNext, double ProgressToNextLevel, int XpCurrent);

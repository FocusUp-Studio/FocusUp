using FocusUp.Application.Strategies;
using FocusUp.Application.Strategies.Interfaces;
using FocusUp.Common.Exceptions;
using FocusUp.Domain.Enums;
using FocusUp.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.Sqlite;
using System;

namespace FocusUp.Application.Services
{
    public class BadgeService
    {
        private readonly UserStatsRepository _userStatsRepository;
        private readonly BadgeRepository _badgeRepository;
        private readonly UserBadgeRepository _userBadgeRepository;
        private readonly List<IBadgeRule> _badgeRules;
        private readonly TaskRepository _taskRepository;

        public BadgeService(UserStatsRepository userStatsRepository, BadgeRepository badgeRepository, UserBadgeRepository userBadgeRepository, IEnumerable<IBadgeRule> badgeRules, TaskRepository taskRepository)
        {
            _userStatsRepository = userStatsRepository;
            _userBadgeRepository = userBadgeRepository;
            _badgeRepository = badgeRepository;
            _badgeRules = badgeRules.ToList();
            _taskRepository = taskRepository;
        }

        public Badge? GetBadgeById(int id) => _badgeRepository.GetById(id);

        public void UpdateBadge(Badge badge) => _badgeRepository.Update(badge);

        public int CreateBadge(Badge badge) => _badgeRepository.Insert(badge);

        public void DeleteBadge(int id) => _badgeRepository.Delete(id);

        public bool ExistsBadgeByName(string name) => _badgeRepository.ExistsByName(name);

        public List<Badge> GetBadgesByRuleType(BadgeRuleType badgeRuleType) => _badgeRepository.GetByRuleType(badgeRuleType);

        public List<Badge> CheckAndAwardBadges(int userId)
        {
            DateTime awardedAt = DateTime.Now;

            var badges = GetAvailableBadges();
            UserStats? userStats = _userStatsRepository.GetByUserId(userId) ?? throw new UserStatsNotFoundException(userId);

            var tasks = _taskRepository.GetAllByUserId(userId) ?? throw new InvalidOperationException("Tasks not found");

            List<Badge> awardedBadges = new();

            var userBadges = _userBadgeRepository.GetByUserId(userId);
            foreach (var badge in badges)
            {
                BadgeRuleType badgeRuleType = badge.RuleType;

                bool hasBadge = HasBadge(userBadges, badge.Id);
                if (hasBadge) continue;

                var rule = _badgeRules.FirstOrDefault(b => b.GetRuleType() == badgeRuleType) ?? throw new BadgeRuleNotFoundException(badgeRuleType, badge.Id);
                bool isUnlocked = rule.IsUnlocked(new BadgeContext(userStats, tasks), badge);
                if (!isUnlocked) continue;

                UserBadge userBadge = new UserBadge(userId, badge.Id, awardedAt);
                _userBadgeRepository.Insert(userBadge);

                awardedBadges.Add(badge);
            }
            return awardedBadges;
        }

        public List<Badge> CheckAndAwardBadges(int userId, SqliteConnection connection, SqliteTransaction transaction, DateTime? lastActiveBeforeCompletion = null)
        {
            DateTime awardedAt = DateTime.Now;

            var badges = _badgeRepository.GetAll(connection, transaction);
            UserStats? userStats = _userStatsRepository.GetByUserId(userId, connection, transaction) ?? throw new UserStatsNotFoundException(userId);

            // Badge evaluation needs the previous activity, before completion updated the database.
            userStats.LastActiveAt = lastActiveBeforeCompletion ?? userStats.LastActiveAt;

            var tasks = _taskRepository.GetAllByUserId(userId, connection, transaction);

            List<Badge> awardedBadges = new();

            var userBadges = _userBadgeRepository.GetByUserId(userId, connection, transaction);
            foreach (var badge in badges)
            {
                BadgeRuleType badgeRuleType = badge.RuleType;

                bool hasBadge = HasBadge(userBadges, badge.Id);
                if (hasBadge) continue;

                var rule = _badgeRules.FirstOrDefault(b => b.GetRuleType() == badgeRuleType) ?? throw new BadgeRuleNotFoundException(badgeRuleType, badge.Id);
                bool isUnlocked = rule.IsUnlocked(new BadgeContext(userStats, tasks), badge);
                if (!isUnlocked) continue;

                UserBadge userBadge = new UserBadge(userId, badge.Id, awardedAt);
                _userBadgeRepository.Insert(userBadge, connection, transaction);

                awardedBadges.Add(badge);
            }
            return awardedBadges;
        }

        public bool HasBadge(List<UserBadge> userBadges, int badgeId) => userBadges.Any(u => u.BadgeId == badgeId);

        public bool HasBadge(int userId, int badgeId)
        {
            var userBadges = _userBadgeRepository.GetByUserId(userId);
            return userBadges.Any(u => u.BadgeId == badgeId);
        }

        public List<Badge> GetUnlockedBadges(int userId)
        {
            var badges = GetAvailableBadges();
            List<Badge> awardedBadges = new();

            var userBadges = _userBadgeRepository.GetByUserId(userId);
            foreach (var badge in badges)
            {
                bool hasBadge = HasBadge(userBadges, badge.Id);
                if (!hasBadge) continue;
                awardedBadges.Add(badge);
            }
            return awardedBadges;
        }

        public List<Badge> GetLockedBadges(int userId)
        {
            var badges = GetAvailableBadges();
            List<Badge> lockedBadges = new();

            var userBadges = _userBadgeRepository.GetByUserId(userId);
            foreach (var badge in badges)
            {
                bool hasBadge = HasBadge(userBadges, badge.Id);
                if (hasBadge) continue;
                lockedBadges.Add(badge);
            }
            return lockedBadges;
        }

        public List<Badge> GetAvailableBadges() => _badgeRepository.GetAll();
    }
}

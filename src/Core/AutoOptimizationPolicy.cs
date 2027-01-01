// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System;
using System.Collections.Generic;
using System.Linq;

namespace WinMemoryCleaner
{
    internal static class AutoOptimizationPolicy
    {
        internal static Enums.Memory.Optimization.Reason? GetTriggerReason(
            int intervalHours,
            DateTimeOffset lastByInterval,
            int freeMemoryThresholdPercent,
            int freeMemoryPercent,
            DateTimeOffset lastByMemoryUsage,
            DateTimeOffset now)
        {
            if (intervalHours > 0 && now.Subtract(lastByInterval).TotalHours >= intervalHours)
            {
                return Enums.Memory.Optimization.Reason.Schedule;
            }

            if (freeMemoryThresholdPercent > 0 &&
                freeMemoryPercent < freeMemoryThresholdPercent &&
                now.Subtract(lastByMemoryUsage).TotalMinutes >= Constants.App.AutoOptimizationMemoryUsageInterval)
            {
                return Enums.Memory.Optimization.Reason.LowMemory;
            }

            return null;
        }

        internal static bool IsTriggerGuardSatisfied(DateTimeOffset now, DateTimeOffset lastTrigger, bool foregroundProcessGuarded, bool pagingCostHigh)
        {
            if (foregroundProcessGuarded || pagingCostHigh || now < lastTrigger)
            {
                return false;
            }

            return now.Subtract(lastTrigger).TotalMinutes >= Constants.App.GuardedTriggerCooldownMinutes;
        }

        internal static bool IsWithinTriggerWindow(DateTimeOffset now, int startHour, int endHour)
        {
            if (startHour < 0 || startHour > 23 || endHour < 0 || endHour > 23)
            {
                return false;
            }

            if (startHour == endHour)
            {
                return true;
            }

            return startHour < endHour
                ? now.Hour >= startHour && now.Hour < endHour
                : now.Hour >= startHour || now.Hour < endHour;
        }

        internal static IList<string> ParseProcessTriggerNames(string configuredNames)
        {
            var names = new List<string>();

            if (string.IsNullOrWhiteSpace(configuredNames))
            {
                return names;
            }

            foreach (var entry in configuredNames.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var normalized = Settings.NormalizeProcessExclusionName(entry);

                if (!string.IsNullOrWhiteSpace(normalized) && !names.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(normalized);

                    if (names.Count >= Constants.App.MaximumProcessTriggerNames)
                    {
                        break;
                    }
                }
            }

            return names;
        }

        internal static bool TryConsumeProcessTrigger(
            IDictionary<string, DateTimeOffset> pendingStarts,
            ICollection<DateTimeOffset> recentRuns,
            IEnumerable<string> configuredNames,
            IEnumerable<string> runningNames,
            DateTimeOffset now)
        {
            if (pendingStarts == null || recentRuns == null || configuredNames == null || runningNames == null)
            {
                return false;
            }

            var hourAgo = now.AddHours(-1);

            foreach (var run in recentRuns.Where(run => run <= hourAgo).ToList())
            {
                recentRuns.Remove(run);
            }

            if (recentRuns.Count >= Constants.App.ProcessTriggerMaxRunsPerHour)
            {
                return false;
            }

            var running = new HashSet<string>(runningNames.Where(name => !string.IsNullOrWhiteSpace(name)), StringComparer.OrdinalIgnoreCase);

            foreach (var name in pendingStarts.Keys.Where(name => !running.Contains(name)).ToList())
            {
                pendingStarts.Remove(name);
            }

            foreach (var name in configuredNames)
            {
                if (string.IsNullOrWhiteSpace(name) || !running.Contains(name))
                {
                    continue;
                }

                DateTimeOffset firstSeen;

                if (!pendingStarts.TryGetValue(name, out firstSeen))
                {
                    pendingStarts[name] = now;
                    continue;
                }

                if (now >= firstSeen && now.Subtract(firstSeen).TotalSeconds >= Constants.App.ProcessTriggerStartupDelaySeconds)
                {
                    pendingStarts.Remove(name);
                    recentRuns.Add(now);
                    return true;
                }
            }

            return false;
        }
    }
}

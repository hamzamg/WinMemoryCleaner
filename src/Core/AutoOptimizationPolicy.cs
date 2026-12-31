// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System;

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
    }
}

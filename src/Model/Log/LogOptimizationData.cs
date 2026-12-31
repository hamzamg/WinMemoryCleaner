// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WinMemoryCleaner
{
    /// <summary>Log Optimization Data</summary>
    public class LogOptimizationData : ILogData, IJsonSerializable
    {
        public LogOptimizationData()
        {
            MemoryAreas = new List<LogOptimizationDataMemoryArea>();
        }

        public double DurationSeconds { get; set; }

        public List<LogOptimizationDataMemoryArea> MemoryAreas { get; private set; }

        public string Reason { get; set; }

        /// <summary>Converts the log optimization data to a JSON-serializable object.</summary>
        /// <returns>An anonymous object ready for JSON serialization.</returns>
        public object ToJson()
        {
            var memoryAreas = MemoryAreas
                .OrderBy(m => m.Name)
                .Select(m => string.IsNullOrEmpty(m.Error)
                    ? new { name = m.Name, durationSeconds = m.DurationSeconds }
                    : (object)new { name = m.Name, durationSeconds = m.DurationSeconds, error = m.Error })
                .ToList();

            return new
            {
                reason = Reason,
                durationSeconds = DurationSeconds,
                memoryAreas
            };
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} ({1:0.0}s) - {2} area(s)", Reason, DurationSeconds, MemoryAreas != null ? MemoryAreas.Count : 0);
        }
    }
}
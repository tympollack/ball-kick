using System;
using System.Collections.Generic;

namespace BallKick.SimCore.AI
{
    /// <summary>
    /// Tracks duct-taped cardboard shin-guard escalation per (windowId, authorityId).
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class ShinGuardTracker
    {
        private readonly Dictionary<string, ShinGuardLevel> _levels = new Dictionary<string, ShinGuardLevel>(StringComparer.Ordinal);

        public ShinGuardLevel GetLevel(string windowId, string authorityId)
        {
            string key = $"{windowId}::{authorityId}";
            return _levels.TryGetValue(key, out var level) ? level : ShinGuardLevel.None;
        }

        public ShinGuardLevel EscalateAfterKneeHit(string windowId, string authorityId)
        {
            string key = $"{windowId}::{authorityId}";
            var current = GetLevel(windowId, authorityId);
            var next = current == ShinGuardLevel.None
                ? ShinGuardLevel.CardboardOne
                : ShinGuardLevel.DoubleCardboard;
            _levels[key] = next;
            return next;
        }

        /// <summary>
        /// Returns true if the cardboard shin guard deflected the knee shot (cracks down 1 tier on heavy/explosive).
        /// </summary>
        public bool ResolveKneeImpact(string windowId, string authorityId, bool cracksGuard, out ShinGuardLevel remaining)
        {
            string key = $"{windowId}::{authorityId}";
            var current = GetLevel(windowId, authorityId);
            if (current == ShinGuardLevel.None)
            {
                remaining = ShinGuardLevel.None;
                return false;
            }

            if (cracksGuard)
            {
                remaining = current == ShinGuardLevel.DoubleCardboard ? ShinGuardLevel.CardboardOne : ShinGuardLevel.None;
                _levels[key] = remaining;
                return false; // cracked right through!
            }

            // Deflected harmlessly into a funny "CARDBOARD!" clang!
            remaining = current;
            return true;
        }

        public void ResetWindow(string windowId)
        {
            var toRemove = new List<string>();
            string prefix = $"{windowId}::";
            foreach (var k in _levels.Keys)
            {
                if (k.StartsWith(prefix, StringComparison.Ordinal)) toRemove.Add(k);
            }
            for (int i = 0; i < toRemove.Count; i++) _levels.Remove(toRemove[i]);
        }

        public void Clear() => _levels.Clear();
    }
}

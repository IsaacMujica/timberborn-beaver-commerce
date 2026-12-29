using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace BeaverExpeditions
{
    /// <summary>
    /// What a beaver was born with, asked from Beaver Library when the player has it. Without that mod, or while its setting for birth stats is off,
    /// everybody counts as 0 and a trip runs as it always did. The player is never told: who looks closely may notice.
    /// </summary>
    public sealed class BirthStats : ILoadableSingleton
    {
        private const string Library = "BeaverLibrary";
        private const string Stats = Library + ".Api.BeaverStats";
        private const string Question = "TryGet";
        private const string Knowledge = Library + ".Api.KnowledgeStats";

        private delegate bool Ask(BaseComponent beaver, out int strength, out int stamina, out int intelligence);

        private Ask _ask;
        private Func<bool> _isOn;

        public void Load()
        {
            // Beaver Library itself goes before anything that stands in for it.
            var api = AppDomain.CurrentDomain.GetAssemblies().OrderByDescending(assembly => assembly.GetName().Name == Library)
                .Select(assembly => assembly.GetType(Stats, false)).FirstOrDefault(type => type != null);
            var method = api?.GetMethod(Question, new[] { typeof(BaseComponent), typeof(int).MakeByRefType(), typeof(int).MakeByRefType(), typeof(int).MakeByRefType() });
            _ask = method == null ? null : Delegate.CreateDelegate(typeof(Ask), method, false) as Ask;
            _isOn = Switch(api?.Assembly.GetType(Knowledge, false));
            if (_ask != null) Debug.Log(ScoutPost.Mark + "Beaver Library's birth stats count on trips");
        }

        public TeamGifts Of(IEnumerable<BaseComponent> team)
        {
            if (_ask == null || !IsOn()) return default;
            var points = new List<(int, int, int)>();
            foreach (var beaver in team) points.Add(_ask == null ? default : Points(beaver));
            return TeamGifts.Of(points);
        }

        /// <summary>The player's own switch in Beaver Library, read each time because it can change while playing. A library without one counts as on.</summary>
        private static Func<bool> Switch(Type knowledge)
        {
            var current = knowledge?.GetProperty("Current");
            var isOn = current?.PropertyType.GetProperty("StatsBonusesOn", typeof(bool));
            if (isOn == null) return () => true;
            return () => current.GetValue(null) is { } stats && (bool)isOn.GetValue(stats);
        }

        private bool IsOn()
        {
            try
            {
                return _isOn();
            }
            catch (Exception error)
            {
                TurnOff(error);
                return false;
            }
        }

        private (int, int, int) Points(BaseComponent beaver)
        {
            try
            {
                return _ask(beaver, out var strength, out var stamina, out var intelligence) ? (strength, stamina, intelligence) : default;
            }
            catch (Exception error)
            {
                TurnOff(error);
                return default;
            }
        }

        /// <summary>The other mod's fault must not end a trip. It is asked no more in this town.</summary>
        private void TurnOff(Exception error)
        {
            _ask = null;
            Debug.LogWarning(ScoutPost.Mark + "birth stats are off: " + error);
        }
    }
}

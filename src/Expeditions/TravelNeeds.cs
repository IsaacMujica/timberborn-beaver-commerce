using Timberborn.BaseComponentSystem;
using Timberborn.Goods;
using Timberborn.NeedSystem;
using UnityEngine;
using Needs = BeaverKit.Needs;

namespace BeaverExpeditions
{
    /// <summary>Eating, drinking and sleeping while a scout is away, with the game's own needs.</summary>
    public sealed class TravelNeeds
    {
        private const string Rest = "Sleep";
        private const string Injury = "Injury";
        private const float InjuryPoints = -.4f; // as an accident in a stock workshop
        private const float AboveDeath = .3f;

        private readonly IGoodService _goods;

        public TravelNeeds(IGoodService goods) => _goods = goods;

        /// <summary>
        /// Eats when one unit fits, as a beaver at home does. Returns how many were used. What is found on the way makes each unit last longer. With
        /// empty packs the need goes down as usual, but not to the end: who starves out there, and when, is up to the rules of the trip.
        /// </summary>
        public int Eat(BaseComponent beaver, string good, int left, double perDay)
        {
            var needs = beaver.GetComponent<NeedManager>();
            var effects = _goods.GetGood(good).ConsumptionEffects;
            var need = effects[0].NeedId;
            var worth = (float)(needs.GetNeedSpec(need).DailyDelta / -perDay); // so that a day takes as much as the plan says
            var used = 0;
            while (used < left && needs.NeedPointsToMax(need) >= worth)
            {
                Needs.Fill(beaver, need, worth);
                for (var index = 1; index < effects.Length; index++) Needs.Fill(beaver, effects[index].NeedId, effects[index].Points);
                used++;
            }

            var missing = needs.GetNeedSpec(need).MinimumValue + AboveDeath - needs.GetNeedPoints(need);
            if (missing > 0) Needs.Fill(beaver, need, missing);
            return used;
        }

        public void Sleep(BaseComponent beaver) => Fill(beaver, Rest);

        /// <summary>A scout who lost the others finds enough to stay alive for some days.</summary>
        public void LiveOffTheLand(BaseComponent beaver, ExpeditionsScoutPostSpec spec)
        {
            Fill(beaver, _goods.GetGood(spec.Food).ConsumptionEffects[0].NeedId);
            Fill(beaver, _goods.GetGood(spec.Water).ConsumptionEffects[0].NeedId);
            Fill(beaver, Rest);
        }

        /// <summary>A scout who comes home hurt needs a bed like anybody else who is hurt.</summary>
        public void Hurt(BaseComponent beaver) => Needs.Fill(beaver, Injury, InjuryPoints);

        private static void Fill(BaseComponent beaver, string need) => Needs.Fill(beaver, need, Mathf.Max(0, beaver.GetComponent<NeedManager>().NeedPointsToMax(need)));
    }
}

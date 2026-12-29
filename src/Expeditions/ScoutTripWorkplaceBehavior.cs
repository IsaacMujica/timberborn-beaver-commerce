using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.Characters;
using Timberborn.EnterableSystem;
using Timberborn.MortalSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;

namespace BeaverExpeditions
{
    /// <summary>
    /// Being away is waiting inside the post, over and over. The game comes back to this behaviour first, so a scout who is away does nothing else,
    /// also at night, and also when it lost its job here. Only stock parts are written into the save, so it opens without the mod.
    /// </summary>
    public sealed class ScoutTripWorkplaceBehavior : WorkplaceBehavior, IAwakableComponent
    {
        private const float WaitHours = .25f;

        private ScoutPost _post;
        private Enterable _inside;

        public void Awake()
        {
            _post = GetComponent<ScoutPost>();
            _inside = GetComponent<Enterable>();
        }

        public override Decision Decide(BehaviorAgent agent)
        {
            var trip = _post.Trip;
            if (!trip.IsRunning) return Decision.ReleaseNow();
            var beaver = agent.GetComponent<Character>();
            var mortal = agent.GetComponent<Mortal>();
            if (!beaver || !mortal || mortal.Dead) return Decision.ReleaseNow();
            var scout = trip.Find(beaver);
            var isAway = trip.HasLeft && scout != null && scout.Place != ScoutPlace.Home;
            if (mortal.IsTimeToDie)
            {
                // At home it dies as every beaver does. Out there the post sees to it in this same moment, and the beaver must not walk out for it.
                return isAway ? Decision.ReturnNextTick() : Decision.ReleaseNow();
            }

            if (!isAway && !IsWanted(trip, scout)) return Decision.ReleaseNow();
            var walk = agent.GetComponent<WalkInsideExecutor>();
            switch (walk.Launch(_inside))
            {
                case ExecutorStatus.Running:
                    return Decision.ReturnWhenFinished(walk);
                case ExecutorStatus.Failure:
                    return Decision.ReleaseNow();
            }

            if (trip.State == TripState.Gathering) scout.Ready = true;
            else if (isAway) _post.LookAfter(agent, scout);
            else _post.CarryAnswer(beaver);
            var wait = agent.GetComponent<WaitExecutor>();
            wait.LaunchForSpecifiedTime(WaitHours);
            return Decision.ReturnWhenFinished(wait);
        }

        /// <summary>Somebody at home is needed: for the team that gathers, or to carry an answer.</summary>
        private static bool IsWanted(Expedition<Character> trip, Scout<Character> scout) =>
            trip.State == TripState.Gathering ? scout != null : trip.WaitsForCarrier;
    }
}

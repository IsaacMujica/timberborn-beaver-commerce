using System;
using System.Linq;
using BeaverKit;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Characters;
using Timberborn.Common;
using Timberborn.EnterableSystem;
using Timberborn.MechanicalSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using UnityEngine;

namespace BeaverExpeditions
{
    /// <summary>A yard where scouts train between two trips.</summary>
    public sealed record ExpeditionsGymSpec : ComponentSpec
    {
        /// <summary>How many can train at once. In the Drill Yard, how many it takes for full power.</summary>
        [Serialize] public int Places { get; init; }
    }

    /// <summary>Counts who trains here. In the Drill Yard they also drive a wheel, and more of them give more power.</summary>
    public sealed class ScoutGym : BaseComponent, IAwakableComponent, IFinishedStateListener, IUpdatableComponent
    {
        private const float PointsPerHour = 2.5f / 16; // 2.5 on a working day
        private const float TurnsPerMinute = 9;
        private const int HighestTitle = 2;
        private const int HighestWithTeacher = 3;

        private readonly RiverLog _log;
        private Transform _wheel;
        private MechanicalNode _node;

        public ScoutGym(RiverLog log) => _log = log;

        public Enterable Enterable { get; private set; }

        public int Places { get; private set; }

        public int Training => Enterable.NumberOfEnterersInside;

        /// <summary>A scout with the last title is among them.</summary>
        public bool HasTeacher => Enterable.EnterersInside.Any(one => IsTeacher(Record(one)));

        public int TeachesUpTo => HasTeacher ? HighestWithTeacher : HighestTitle;

        public void Awake()
        {
            Enterable = GetComponent<Enterable>();
            Places = GetComponent<ExpeditionsGymSpec>().Places;
            _node = GetComponent<MechanicalNode>();
            var wheel = GameObject.GetAllChildren().FirstOrDefault(child => child.name == "#Wheel");
            if (wheel) _wheel = wheel.transform;
            DisableComponent();
        }

        public void OnEnterFinishedState()
        {
            _log.Gyms.Add(this);
            Enterable.EntererAdded += OnArrival;
            Enterable.EntererRemoved += OnLeaving;
            GivePower();
        }

        public void OnExitFinishedState()
        {
            _log.Gyms.Remove(this);
            Enterable.EntererAdded -= OnArrival;
            Enterable.EntererRemoved -= OnLeaving;
            DisableComponent();
        }

        /// <summary>Only while somebody runs in the wheel.</summary>
        public void Update() => _wheel.Rotate(0, 0, TurnsPerMinute * 6 * Time.deltaTime, Space.Self);

        /// <summary>Scouts who can learn here, and one teacher for as long as a scout at home has something to learn from that teacher.</summary>
        public bool Wants(ScoutRecord record)
        {
            if (record.Title < TeachesUpTo) return true;
            if (record.Title != RiverRules.Levels) return false;
            var teacher = Enterable.EnterersInside.Select(Record).FirstOrDefault(IsTeacher);
            return (!teacher || teacher == record) && _log.Posts.SelectMany(post => post.GetComponent<Workplace>().AssignedWorkers).Any(CanLearn);
        }

        /// <summary>Half an hour of hurdles. A teacher makes it count twice.</summary>
        public void Train(ScoutRecord record, float hours)
        {
            if (record.Title >= TeachesUpTo) return;
            record.Points += PointsPerHour * hours * (HasTeacher ? 2 : 1);
        }

        private static ScoutRecord Record(BaseComponent visitor) => visitor.GetComponent<ScoutRecord>();

        private static bool IsTeacher(ScoutRecord record) => record && record.Title == RiverRules.Levels;

        private static bool CanLearn(Worker worker)
        {
            var record = Record(worker);
            return record && record.Title < HighestWithTeacher && Life.AwayWith(record) == null;
        }

        private void OnArrival(object sender, EntererAddedEventArgs e) => GivePower();

        private void OnLeaving(object sender, EntererRemovedEventArgs e) => GivePower();

        private void GivePower()
        {
            if (_node) _node.SetOutputMultiplier(Mathf.Min(1, Training / (float)Places));
            if (!_wheel) return;
            if (Training > 0) EnableComponent();
            else DisableComponent();
        }
    }

    /// <summary>Scouts with nothing to do walk to the nearest yard and train. It counts as work, and the next trip calls them back.</summary>
    public sealed class TrainingWorkplaceBehavior : WorkplaceBehavior, IAwakableComponent
    {
        private const float Hours = .5f;

        private readonly RiverLog _log;
        private BlockObject _block;

        public TrainingWorkplaceBehavior(RiverLog log) => _log = log;

        public void Awake() => _block = GetComponent<BlockObject>();

        public override Decision Decide(BehaviorAgent agent)
        {
            var record = agent.GetComponent<ScoutRecord>();
            if (_log.Gyms.Count == 0 || !record || !ExpeditionSettings.Enabled) return Decision.ReleaseNow();
            var inside = agent.GetComponent<Enterer>().CurrentBuilding;
            var gym = _log.Gyms.Where(one => one.Wants(record) && (one.Enterable == inside || one.Enterable.CanReserveSlot)).OrderBy(Distance).FirstOrDefault();
            if (!gym) return Decision.ReleaseNow();
            var walk = agent.GetComponent<WalkInsideExecutor>();
            switch (walk.Launch(gym.Enterable))
            {
                case ExecutorStatus.Running:
                    return Decision.ReleaseWhenFinished(walk);
                case ExecutorStatus.Failure:
                    return Decision.ReleaseNow();
            }

            gym.Train(record, Hours);
            var wait = agent.GetComponent<WaitExecutor>();
            wait.LaunchForSpecifiedTime(Hours);
            return Decision.ReleaseWhenFinished(wait);
        }

        private int Distance(ScoutGym gym) => (gym.GetComponent<BlockObject>().Coordinates - _block.Coordinates).sqrMagnitude;
    }
}

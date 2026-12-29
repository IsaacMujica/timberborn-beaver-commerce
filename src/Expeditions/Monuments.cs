using System;
using System.Collections.Generic;
using Timberborn.BlockObjectTools;
using Timberborn.BlueprintSystem;
using Timberborn.CoreUI;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using Timberborn.ToolSystem;

namespace BeaverExpeditions
{
    /// <summary>A monument for what the town chose at the source of the river.</summary>
    public sealed record ExpeditionsMonumentSpec : ComponentSpec
    {
        /// <summary>GateOpened or SpringPlanted.</summary>
        [Serialize] public string Ending { get; init; }
    }

    /// <summary>
    /// Keeps the button of a monument locked until the town has made that choice. The game allows one lock for a button, and its own lock is for
    /// buildings with a science price, so a monument has none.
    /// </summary>
    public sealed class MonumentLocker : IToolLocker
    {
        private readonly RiverLog _log;
        private readonly DialogBoxShower _dialogs;
        private readonly ILoc _loc;
        private readonly List<(Ending Ending, ITool Tool)> _locked = new List<(Ending, ITool)>();

        public MonumentLocker(RiverLog log, DialogBoxShower dialogs, ILoc loc)
        {
            _log = log;
            _dialogs = dialogs;
            _loc = loc;
        }

        public bool ShouldLock(ITool tool)
        {
            var ending = EndingOf(tool);
            if (ending == Ending.None || _log.Endings.Contains(ending)) return false;
            _locked.Add((ending, tool));
            return true;
        }

        public void TryToUnlock(ITool tool, Action successCallback, Action failCallback)
        {
            if (_log.Endings.Contains(EndingOf(tool))) successCallback();
            else _dialogs.Create().SetMessage(_loc.T("BeaverExpeditions.MonumentLocked")).SetConfirmButton(failCallback).Show();
        }

        /// <summary>The locked buttons of one ending. They are given out once.</summary>
        public IReadOnlyList<ITool> Take(Ending ending)
        {
            var tools = _locked.FindAll(entry => entry.Ending == ending).ConvertAll(entry => entry.Tool);
            _locked.RemoveAll(entry => entry.Ending == ending);
            return tools;
        }

        private static Ending EndingOf(ITool tool) =>
            (tool as BlockObjectTool)?.Template.GetSpec<ExpeditionsMonumentSpec>() is { } monument && Enum.TryParse<Ending>(monument.Ending, out var ending) ? ending : Ending.None;
    }

    /// <summary>Opens the monument's button after the choice. Apart from the locker, because the game's lock service needs that first.</summary>
    public sealed class MonumentGiver : ILoadableSingleton
    {
        private readonly RiverLog _log;
        private readonly MonumentLocker _locker;
        private readonly ToolUnlockingService _locks;

        public MonumentGiver(RiverLog log, MonumentLocker locker, ToolUnlockingService locks)
        {
            _log = log;
            _locker = locker;
            _locks = locks;
        }

        public void Load() => _log.Chosen += Give;

        private void Give(Ending ending)
        {
            foreach (var tool in _locker.Take(ending))
            {
                if (_locks.IsLocked(tool)) _locks.Unlock(tool);
            }
        }
    }
}

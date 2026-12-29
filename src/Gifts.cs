using System;
using System.Collections.Generic;
using System.Globalization;
using Timberborn.BlockObjectTools;
using Timberborn.CoreUI;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using Timberborn.ToolSystem;
using UnityEngine;

namespace BeaverCommerce
{
    /// <summary>
    /// Keeps the button of a town's gift locked until its project is done. The game allows one lock for a button, and its own lock is for
    /// buildings with a science price, so a gift has none.
    /// </summary>
    public sealed class GiftLocker : IToolLocker
    {
        private readonly Ledger _ledger;
        private readonly DialogBoxShower _dialogs;
        private readonly ILoc _loc;
        private readonly List<(string Town, ITool Tool)> _locked = new List<(string, ITool)>();
        private readonly Dictionary<string, Sprite> _icons = new Dictionary<string, Sprite>();

        public GiftLocker(Ledger ledger, DialogBoxShower dialogs, ILoc loc)
        {
            _ledger = ledger;
            _dialogs = dialogs;
            _loc = loc;
        }

        public bool ShouldLock(ITool tool)
        {
            var town = TownOf(tool);
            if (town == null) return false;
            _icons[town] = ((BlockObjectTool)tool).Template.GetSpec<LabeledEntitySpec>().Icon.Asset;
            if (_ledger.Rules[town].ProjectDone) return false;
            _locked.Add((town, tool));
            return true;
        }

        public void TryToUnlock(ITool tool, Action successCallback, Action failCallback)
        {
            var town = _ledger.Rules[TownOf(tool)];
            if (town.ProjectDone) successCallback();
            else _dialogs.Create().SetMessage(string.Format(CultureInfo.InvariantCulture, _loc.T("BeaverCommerce.GiftLocked"), _ledger.NameOf(town))).SetConfirmButton(failCallback).Show();
        }

        /// <summary>The picture of a town's gift, or null. The game asks about every button of this faction while it builds the toolbar.</summary>
        public Sprite IconOf(string town) => _icons.TryGetValue(town, out var icon) ? icon : null;

        /// <summary>The locked buttons of one town. They are given out once.</summary>
        public IReadOnlyList<ITool> Take(Town town)
        {
            var tools = _locked.FindAll(entry => entry.Town == town.Id).ConvertAll(entry => entry.Tool);
            _locked.RemoveAll(entry => entry.Town == town.Id);
            return tools;
        }

        private static string TownOf(ITool tool) => (tool as BlockObjectTool)?.Template.GetSpec<CommerceTownGiftSpec>()?.Town;
    }

    /// <summary>Opens the gift's button when a project is finished. Apart from the locker, because the game's lock service needs that first.</summary>
    public sealed class GiftGiver : ILoadableSingleton
    {
        private readonly Ledger _ledger;
        private readonly GiftLocker _locker;
        private readonly ToolUnlockingService _locks;

        public GiftGiver(Ledger ledger, GiftLocker locker, ToolUnlockingService locks)
        {
            _ledger = ledger;
            _locker = locker;
            _locks = locks;
        }

        public void Load() => _ledger.ProjectFinished += Give;

        private void Give(Town town)
        {
            foreach (var tool in _locker.Take(town))
            {
                if (_locks.IsLocked(tool)) _locks.Unlock(tool);
            }
        }
    }
}

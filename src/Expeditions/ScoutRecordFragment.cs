using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using UnityEngine.UIElements;

namespace BeaverExpeditions
{
    /// <summary>One line on the panel of a beaver who was on the river.</summary>
    public sealed class ScoutRecordFragment : IEntityPanelFragment
    {
        private readonly RiverTexts _texts;
        private VisualElement _root;
        private Label _text;
        private ScoutRecord _record;
        private double _shown;

        public ScoutRecordFragment(RiverTexts texts) => _texts = texts;

        public VisualElement InitializeFragment()
        {
            _root = new NineSliceVisualElement();
            _root.AddToClassList("entity-sub-panel");
            _root.AddToClassList("bg-sub-box--green");
            _text = new Label();
            _text.AddToClassList("entity-panel__text");
            _text.style.whiteSpace = WhiteSpace.Normal;
            _root.Add(_text);
            _root.ToggleDisplayStyle(false);
            return _root;
        }

        public void ShowFragment(BaseComponent entity)
        {
            _record = entity.GetComponent<ScoutRecord>();
            _shown = -1;
            UpdateFragment();
        }

        public void ClearFragment()
        {
            _record = null;
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            var visible = _record && _record.Points > 0;
            _root.ToggleDisplayStyle(visible);
            if (!visible || _record.Points == _shown) return;
            _shown = _record.Points;
            var next = RiverRules.NextTitleAt(_record.Title);
            _text.text = _texts.T("Record", _texts.Title(_record.Title), _record.Trips, _record.Days, _record.Farthest) +
                         (next > 0 ? "\n" + _texts.T("Record.Next", _texts.Title(_record.Title + 1), 100 * _record.Points / next) : string.Empty);
        }
    }
}

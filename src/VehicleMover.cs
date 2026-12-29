using Timberborn.BaseComponentSystem;
using Timberborn.Common;
using UnityEngine;

namespace BeaverCommerce
{
    /// <summary>
    /// Moves the lantern or plane away from the dock and back. Only for the eye: the flight itself is counted by TradeDock.
    /// Three leave one after another, played by the same model. Runs only while something moves, and stops with the game when it is paused.
    /// </summary>
    public sealed class VehicleMover : BaseComponent, IAwakableComponent, IUpdatableComponent
    {
        private const int VehiclesPerFlight = 3;
        private const float ShrinkFrom = .75f; // far away it gets smaller, so it doesn't vanish in one frame

        private Transform _vehicle;
        private Vector3 _home;
        private Vector3 _size;
        private bool _isPlane;
        private bool _landing;
        private int _left;
        private float _time;

        private float Duration => _isPlane ? 3.5f : 9;

        public void Awake()
        {
            _vehicle = GameObject.FindChild("#Vehicle").transform;
            _home = _vehicle.localPosition;
            _size = _vehicle.localScale;
            _isPlane = GetComponent<CommerceTradeDockSpec>().UsesCatapult;
            DisableComponent();
        }

        public void Show(bool isHome)
        {
            _vehicle.localPosition = _home;
            _vehicle.localScale = _size;
            _vehicle.gameObject.SetActive(isHome);
            DisableComponent();
        }

        public void Launch() => Play(false, VehiclesPerFlight);

        public void Land() => Play(true, 1);

        public void Update()
        {
            _time += Time.deltaTime / Duration;
            if (_time >= 1)
            {
                _time -= 1;
                if (--_left <= 0)
                {
                    Show(_landing);
                    return;
                }
            }

            Place(_landing ? 1 - _time : _time);
        }

        private void Play(bool landing, int vehicles)
        {
            _landing = landing;
            _left = vehicles;
            _time = 0;
            _vehicle.gameObject.SetActive(true);
            Place(landing ? 1 : 0);
            EnableComponent();
        }

        /// <summary>way: 0 at the dock, 1 far away.</summary>
        private void Place(float way)
        {
            _vehicle.localPosition = _home + (_isPlane ? _landing ? Approach(way) : Catapulted(way) : Drifting(way));
            _vehicle.localScale = _size * Mathf.Lerp(1, .02f, Mathf.InverseLerp(ShrinkFrom, 1, way));
        }

        /// <summary>Out from under its frame first, then up on the wind. y is up, z leads away from the hut.</summary>
        private static Vector3 Drifting(float way)
        {
            var up = Mathf.Max(0, way - .12f);
            return new Vector3(Mathf.Sin(way * 9) * way * 1.5f, up * (6 + 10 * up), Mathf.SmoothStep(0, 1.3f, way / .15f) + 14 * way * way);
        }

        /// <summary>Along the rail, which climbs 0.29 a tile to the right.</summary>
        private static Vector3 Catapulted(float way)
        {
            var far = 30 * way * way;
            return new Vector3(far, far * .2917f, 0);
        }

        /// <summary>Planes come home from the left, nose first, and settle on the rail.</summary>
        private static Vector3 Approach(float way)
        {
            var far = 30 * way * way;
            return new Vector3(-far, far * .25f, 0);
        }
    }
}

using System;
using System.Linq;
using Timberborn.Localization;
using Timberborn.QuickNotificationSystem;
using Timberborn.SingletonSystem;
using Timberborn.TimeSystem;
using UnityEngine;

namespace BeaverExpeditions
{
    /// <summary>Once a day: what the open camps have to tell, and what they send.</summary>
    public sealed class CampLife : ILoadableSingleton
    {
        private const double VolunteerPoints = 3; // half of the first title

        private readonly EventBus _events;
        private readonly RiverLog _log;
        private readonly Homecoming _homecoming;
        private readonly QuickNotificationService _notifications;
        private readonly ILoc _loc;

        public CampLife(EventBus events, RiverLog log, Homecoming homecoming, QuickNotificationService notifications, ILoc loc)
        {
            _events = events;
            _log = log;
            _homecoming = homecoming;
            _notifications = notifications;
            _loc = loc;
        }

        public void Load() => _events.Register(this);

        [OnEvent]
        public void OnDaytimeStart(DaytimeStartEvent _)
        {
            if (!ExpeditionSettings.Enabled || _log.Posts.Count == 0) return;
            foreach (var part in _log.Camps.Keys.ToList()) Tell(part);
            _log.TestCampNews = false;
        }

        public void Tell(int part)
        {
            var searching = _log.Posts.FirstOrDefault(post => post.Trip.Missing > 0);
            var news = _log.CampNews(part, searching, _log.TestCampNews);
            if (news < 0) return;
            var post = _log.Posts[0];
            var place = _log.FoundIn(part, PlaceKind.Camp);
            _log.WriteCampNews(news, place);
            foreach (var effect in _log.Book.CampNews[news].Effects)
            {
                var amount = (int)effect.Value;
                switch (effect.Key)
                {
                    case 'f':
                        post.ReceiveGood(post.Spec.Food, amount);
                        break;
                    case 'l':
                        post.ReceiveGood(post.Spec.Letter, amount);
                        break;
                    case 's':
                        post.Receive('s', (int)Math.Round(RiverRules.Unit('s', part) * 2));
                        break;
                    case 'p' or 'g' or 'b' or 'q':
                        post.Receive(effect.Key, amount);
                        break;
                    case 'v':
                        _homecoming.Welcome(post, amount, VolunteerPoints);
                        break;
                    case 'n':
                        foreach (var found in _log.Reveal(new[] { _log.DrawPlace(part, false, Array.Empty<int>()) }.Where(index => index >= 0))) _log.WritePlace(found);
                        break;
                    case 'c':
                        searching.Trip.FindOneAlive();
                        break;
                }
            }

            _notifications.SendNotification(string.Format(_loc.T("BeaverExpeditions.CampNews"), _loc.T(RiverTexts.Prefix + "Place." + _log.PlaceId(place) + ".Name"), _loc.T(RiverTexts.Prefix + $"Camp.{news + 1}.T")));
            Debug.Log($"{ScoutPost.Mark}camp of part {part}: news {news + 1}");
        }
    }
}

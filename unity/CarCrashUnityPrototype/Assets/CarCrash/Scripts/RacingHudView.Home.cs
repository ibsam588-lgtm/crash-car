using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView
    {
        private Text _homeRide, _homeTrial, _homeTime;
        private RacingHudGraphic _sunIcon;
        private DateTime _homeDay;
        private CityLightingRig.TimeOfDay _shownTime;

        private void BuildHome(Transform root)
        {
            var pad = _portrait ? 16f : 36f;
            var w = _width - pad * 2;
            var right = _width - pad;
            var headerY = _portrait ? 14f : 20f;
            var settingsWidth = Mathf.Min(Mathf.Max(110, Units(81)), (w - 20f) / 3f);
            var cycle = ActionButton(root, "Cycle lighting", "", _portrait ? pad : right - 3 * settingsWidth - 16,
                headerY, settingsWidth, 44, CycleLighting, PanelColor, White, 14);
            _sunIcon = Shape(cycle.transform, "Time of day", 10, 11, 22, 22, RacingHudGraphic.Shape.Icon, CoastalHudTheme.Amber);
            _homeTime = cycle.GetComponentInChildren<Text>();
            _homeTime.rectTransform.anchoredPosition = new Vector2(32, 0);
            _homeTime.rectTransform.sizeDelta = new Vector2(settingsWidth - 36, 44);
            FitLine(_homeTime, 12);
            ActionButton(root, "Home driving guide", "Controls", right - settingsWidth * 2 - 8, headerY,
                settingsWidth, 44, () => ShowHelp(true), PanelColor, White, 15);
            ActionButton(root, "Home settings", "Settings", right - settingsWidth, headerY,
                settingsWidth, 44, () => ShowSettings(true), PanelColor, White, 15);

            var logoWidth = _portrait ? Mathf.Min(w * .88f, _height * .46f) : Mathf.Min(w * .39f, _height * .72f);
            PlaceLogo(root, "Coastal Circuit home logo", _portrait ? (_width - logoWidth) * .5f : pad,
                _portrait ? _height * .105f : _height * .12f, logoWidth);

            // Keep the live vehicle centered in the gap between branding and controls.
            var gap = _portrait ? 10 : 14;
            var bottom = _height - (Application.isMobilePlatform ? 16f : 34f);
            var h = _portrait ? Mathf.Min(100f, _height * .114f) : Mathf.Min(138f, _height * .19f);
            var y = bottom - h;
            var heroWidth = _portrait ? w : (w - gap * 2) * .39f;
            var half = _portrait ? (w - gap) / 2 : (w - heroWidth - 2 * gap) / 2;
            var heroY = _portrait ? y - gap - h : y;
            var heroX = _portrait ? (_width - w) * .5f : pad;
            var otherX = _portrait ? heroX : pad + heroWidth + gap;
            var rideWidth = _portrait ? w : Mathf.Min(420, w * .43f);
            var ride = ActionButton(root, "Open garage", "", heroX, heroY - gap - 56,
                rideWidth, 56, _session.OpenGarage, PanelColor, White);
            Glyph(ride.transform, RacingHudGraphic.Symbol.Garage, 15, 15, 26, Accent);
            _homeRide = Label(ride.transform, "", 53, 0, rideWidth - 168, 56, 18, White);
            FitLine(_homeRide, 13);
            Label(ride.transform, "Garage", rideWidth - 108, 0, 66, 56, 15, Accent, TextAnchor.MiddleRight).font = _mediumFont;
            Glyph(ride.transform, RacingHudGraphic.Symbol.ArrowRight, rideWidth - 34, 18, 20, Accent);
            ModeCard(root, "Impact Run", "Impact Run", "Smash targets for points", heroX, heroY, heroWidth, h,
                _session.StartImpactRun, RacingHudGraphic.Shape.ImpactArt, Primary, Ink);
            ModeCard(root, "Race mode", "Race", "Time trials", otherX, y, half, h,
                _session.StartTimeTrial, RacingHudGraphic.Shape.RaceArt, new Color32(22, 82, 88, 253), White);
            ModeCard(root, "Free Drive", "Free Drive", "Smash streaks", otherX + half + gap, y, half, h,
                _session.StartFreeDrive, RacingHudGraphic.Shape.CoastArt, new Color32(37, 44, 76, 253), White);

            var dailyWidth = _portrait ? Mathf.Min(w, 330) : Mathf.Min(rideWidth, 370);
            var dailyY = _portrait ? _height * .105f + logoWidth / LogoAspect + 12f : _height * .12f + logoWidth / LogoAspect + 14f;
            var daily = ActionButton(root, "Today’s race", "", _portrait ? (_width - dailyWidth) / 2f : pad,
                dailyY, dailyWidth, 44, () => { _session.StartTimeTrial(); _session.ToggleDailyTrial(); }, PanelColor, White);
            _homeTrial = Label(daily.transform, "", 15, 0, dailyWidth - 50, 44, 15, CoastalHudTheme.Amber);
            FitLine(_homeTrial, 12);
            Glyph(daily.transform, RacingHudGraphic.Symbol.ArrowRight, dailyWidth - 33, 12, 20, CoastalHudTheme.Amber);
            if (!Application.isMobilePlatform)
                Label(root, "Enter for Impact Run     /     G for Garage", pad, _height - 29, w, 23, 13, White);
        }

        private Text FitLine(Text label, int min)
        {
            label.font = _displayFont;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = min;
            label.resizeTextMaxSize = label.fontSize;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }

        private void ModeCard(Transform root, string name, string title, string subtitle, float x, float y,
            float w, float h, UnityAction onClick, RacingHudGraphic.Shape art, Color background, Color foreground)
        {
            var main = art == RacingHudGraphic.Shape.ImpactArt;
            var card = ActionButton(root, name, "", x, y, w, h, onClick, background, foreground);
            var shell = (RacingHudGraphic)card.targetGraphic;
            shell.cornerRadius = 18;
            shell.borderColor = new Color(1, 1, 1, .32f);
            var inset = w < 225 ? 13 : 20;
            var artWidth = Mathf.Min(w * (main ? .41f : .38f), h * (main ? 1.65f : 1.24f));
            Shape(card.transform, name + " illustration", w - artWidth - 6, 5, artWidth, h - 10, art, Color.white);
            var textWidth = w - inset - artWidth - 6;
            var headline = main ? 32 : 25;
            FitLine(Label(card.transform, title, inset, h * .5f - 33, textWidth, 40, headline, foreground), 14);
            var detail = Label(card.transform, subtitle, inset, h * .5f + 6, textWidth, 25, main ? 15 : 14,
                main ? Ink : new Color32(196, 231, 225, 255));
            FitLine(detail, 11).font = _mediumFont;
        }

        private void CycleLighting()
        {
            var next = CityLightingRig.CurrentTime switch
            {
                CityLightingRig.TimeOfDay.Day => CityLightingRig.TimeOfDay.Sunset,
                CityLightingRig.TimeOfDay.Sunset => CityLightingRig.TimeOfDay.Night,
                _ => CityLightingRig.TimeOfDay.Day
            };
            CityLightingRig.SetTimeOfDay(next);
            RefreshHome();
        }

        private void RefreshHome()
        {
            var current = _session.Garage?.Current;
            SetText(_homeRide, current == null ? "Roadbreaker" : current.shortName);
            var today = DateTime.UtcNow;
            _homeDay = today.Date;
            var best = TimeTrialCareer.DailyBest(TimeTrialCareer.DayKey(today));
            SetText(_homeTrial, "Daily race   /   " + (best > 0 ? "Best " + TimeTrialCareer.Format(best) :
                TimeTrialCareer.Levels[TimeTrialCareer.DailyLevel(today)].Name));
            _shownTime = CityLightingRig.CurrentTime;
            SetText(_homeTime, _shownTime.ToString());
            _sunIcon.symbol = _shownTime switch
            {
                CityLightingRig.TimeOfDay.Sunset => RacingHudGraphic.Symbol.Sunset,
                CityLightingRig.TimeOfDay.Night => RacingHudGraphic.Symbol.Night,
                _ => RacingHudGraphic.Symbol.Day
            };
            _sunIcon.SetVerticesDirty();
        }
    }
}

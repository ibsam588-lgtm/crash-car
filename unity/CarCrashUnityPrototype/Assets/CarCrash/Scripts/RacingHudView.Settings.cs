using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView
    {
        private GameObject _settings;
        private Button _motionSetting, _centerSetting, _demoSetting;
        private Text _weatherState, _motionState, _steeringState, _effectsState, _demoState, _settingsHint;
        private RacingHudGraphic _steeringDot, _settingsTiltDot;
        private readonly (Graphic tile, Text label, Graphic icon)[] _lightingOptions = new (Graphic, Text, Graphic)[3];
        private Text _musicState;
        private Button _velocitySetting, _adaptiveSetting;

        public bool SettingsVisible => _settings != null && _settings.activeSelf;

        public void ShowSettings(bool visible)
        {
            if (_settings == null) return;
            if (visible && (_session.MapVisible || _session.Phase is not (CarCrashHudInput.RunPhase.Home or CarCrashHudInput.RunPhase.Paused)))
                return;
            if (visible)
            {
                ShowHelp(false);
                ReleaseControls();
                RefreshSettings();
            }
            _settings.SetActive(visible);
        }

        private void BuildSettings(Transform root)
        {
            Dim(root);
            var width = Mathf.Min(_width - 30f, _portrait ? Mathf.Max(450f, Units(280f)) : 690f);
            var columns = !_portrait && width > 555f ? 2 : 1;
            const float pad = 20f, gap = 9f;
            var optionCount = 8;
#if UNITY_IOS && !UNITY_EDITOR
            optionCount++; // Asset credits
            var adControlsAvailable = iOSAppServices.AdControlsAvailable;
            if (adControlsAvailable) optionCount += 2;
#endif
            // The soundtrack selector occupies one full row below Music and Sound effects.
            var rows = Mathf.CeilToInt((float)optionCount / columns) + 1;
            var header = Mathf.Max(62f, Units(52f));
            var footer = Mathf.Max(110f, Units(90f));
            var rowHeight = Mathf.Max(_compactWide ? 47f : 58f, Units(44f));
            var optionsHeight = rows * rowHeight + (rows - 1) * gap;
            var height = Mathf.Min(_height - 26f, header + optionsHeight + footer);
            var columnWidth = (width - 2f * pad - (columns - 1) * gap) / columns;
            var panel = Shape(root,"Settings panel",(_width - width)*.5f,(_height - height)*.5f,width,height,
                RacingHudGraphic.Shape.Panel,PanelColor);
            Label(panel.transform,"Settings",pad,12f,width - 2f*pad,39f,29,White);
            if (_session.MotionSteeringAvailable)
            {
                // Preview the same neutral mark and tilt range before driving.
                var span = Mathf.Min(width * .32f, 124f);
                _settingsTiltDot = SteeringTrack(panel.transform, width - pad - span, 31f, span);
            }
            var optionsRoot = panel.transform;
            var optionsY = header;
            var viewportHeight = height - header - footer;
            if (viewportHeight < optionsHeight - .01f)
            {
                var viewport = Solid(panel.transform,"Settings options viewport",0f,header,width,Mathf.Max(16f,viewportHeight),Color.clear);
                viewport.GetComponent<Image>().raycastTarget = true;
                viewport.gameObject.AddComponent<RectMask2D>();
                var scroll = viewport.gameObject.AddComponent<ScrollRect>();
                scroll.viewport = viewport;
                scroll.content = Rect(viewport,"Settings options",0f,0f,width,optionsHeight);
                scroll.horizontal = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = 32f;
                optionsRoot = scroll.content;
                optionsY = 0f;
            }

            float RowY(int index) => optionsY + (index / columns + (index >= 4 ? 1 : 0)) * (rowHeight + gap);
            Button Option(int index, string name, string title, UnityAction action, out Text state)
            {
                var x = pad + index % columns * (columnWidth + gap);
                return SettingsOption(optionsRoot, name, title, x, RowY(index), columnWidth, rowHeight, action, out state);
            }

            _motionSetting = Option(0,"Motion steering setting","Motion steering",() =>
            {
                _session.SetMotionSteeringEnabled(!_session.MotionSteeringEnabled);
                RefreshSettings();
            },out _motionState);
            _centerSetting = Option(1,"Center tilt steering","Center tilt",() =>
            {
                _session.CenterMotionSteering();
                RefreshSettings();
            },out _);
            Option(2,"Music setting","Music",() =>
            {
                _session.Soundtrack.SetMusicEnabled(!_session.Soundtrack.MusicEnabled);
                RefreshSettings();
            },out _musicState);
            Option(3,"Sound effects setting","Sound effects",() =>
            {
                _session.Soundtrack.SetEffectsEnabled(!_session.Soundtrack.EffectsEnabled);
                RefreshSettings();
            },out _effectsState);
            BuildSoundtrackOptions(optionsRoot, pad, RowY(3) + rowHeight + gap, width - pad * 2f, rowHeight);
            BuildLightingOptions(optionsRoot, pad, RowY(4), columnWidth, rowHeight);
            _demoSetting = Option(5,"Replay driving demo","Driving demo",() =>
            {
                ShowSettings(false);
                _session.StartDrivingDemo();
            },out _demoState);
            Option(6, "Weather", "Rain showers", () =>
            {
                CoastalDrive.SetRainEnabled(!CoastalDrive.RainEnabled);
                RefreshSettings();
                if (_home.activeSelf) RefreshHome();
            }, out _weatherState);
            Option(7, "Steering feel setting", "Steering feel", () =>
            {
                _session.CycleSteeringFeel();
                RefreshSettings();
            }, out _steeringState);

#if UNITY_IOS && !UNITY_EDITOR
            Option(8, "Asset credits", "Asset credits", iOSAppServices.OpenAssetCredits, out var creditsState);
            SetText(creditsState, "View");
            if (adControlsAvailable)
            {
                Option(9, "Ad privacy choices", "Ad privacy", iOSAppServices.OpenAdPrivacy, out var adPrivacyState);
                SetText(adPrivacyState, "Options");
                Option(10, "Report an inappropriate ad", "Report an ad", iOSAppServices.ReportAd, out var reportState);
                SetText(reportState, "Report");
            }
#endif

            var contentBottom = height - footer;
            _settingsHint = Label(panel.transform,"",pad,contentBottom+6f,width-2f*pad,footer-56f,14,Muted);
            var doneHeight = Mathf.Max(42f, Units(40f));
            var footerButtonY = height - doneHeight - 12f;
            var footerButtonsWidth = width - 2f * pad - gap;
            var privacyButtonWidth = footerButtonsWidth * .56f;
            ActionButton(panel.transform, "Privacy policy setting", "Privacy policy", pad, footerButtonY, privacyButtonWidth, doneHeight,
                () => Application.OpenURL("https://corsairlabs.com/crash-car-elysian-privacy-policy"), TileColor, White);
            ActionButton(panel.transform, "Close settings", "Done", pad + privacyButtonWidth + gap, footerButtonY, footerButtonsWidth - privacyButtonWidth, doneHeight,
                () => ShowSettings(false), Primary, Ink);
        }

        private RacingHudGraphic SteeringTrack(Transform parent, float x, float y, float width)
        {
            var track = Solid(parent, "Steering range", x, y - 1f, width, 2f, new Color(.72f, .87f, .85f, .38f));
            Solid(track, "Neutral", width * .5f - 1, -4, 2, 10, White);
            var dot = Shape(track, "Steering input", width * .5f - 5, -4, 10, 10, RacingHudGraphic.Shape.Circle, Accent);
            dot.strokeWidth = 1f;
            dot.borderColor = Ink;
            return dot;
        }

        internal void RefreshSteeringFeedback()
        {
            var preview = SettingsVisible;
            var dot = preview ? _settingsTiltDot : _steeringDot;
            if (dot == null) return;
            var track = (RectTransform)dot.transform.parent;
            if (preview && track.gameObject.activeSelf != _session.MotionSteeringEnabled)
                track.gameObject.SetActive(_session.MotionSteeringEnabled);
            if (!track.gameObject.activeInHierarchy) return;
            var steer = preview ? _session.MotionValue : _session.vehicle.CurrentSteer;
            var travel = track.sizeDelta.x - 10f;
            dot.rectTransform.anchoredPosition = new Vector2((1f + steer) * travel * .5f, 4f);
            dot.color = _session.MotionSteeringCalibrating || _session.MotionSignalLost ? CoastalHudTheme.Amber :
                Mathf.Abs(steer) < .001f ? Accent : White;
        }

        private void BuildSoundtrackOptions(Transform parent, float x, float y, float width, float height)
        {
            const float gap = 7f;
            var captionWidth = width >= Mathf.Max(410f, Units(410f)) ? Mathf.Min(width * .3f, 165f) : 0f;
            if (captionWidth > 0f)
                FitLine(Label(parent, "Soundtrack", x + 13f, y, captionWidth - 18f, height, 16, White), 12).font = _mediumFont;
            var cell = (width - captionWidth - gap) * .5f;
            Button Choice(string name, string title, float start, bool adaptive)
            {
                var choice = ActionButton(parent, name, title, start, y, cell, height, () =>
                {
                    _session.Soundtrack.SetAdaptiveMusic(adaptive);
                    RefreshSettings();
                }, TileColor, White);
                FitLine(choice.GetComponentInChildren<Text>(true), 12).font = _mediumFont;
                return choice;
            }

            _velocitySetting = Choice("Chase Velocity setting", "Chase Velocity", x + captionWidth, false);
            _adaptiveSetting = Choice("Adaptive music setting", "Adaptive mix", x + captionWidth + cell + gap, true);
        }

        private static void TintSoundtrackOption(Button option, bool selected)
        {
            option.targetGraphic.color = selected ? Accent : TileColor;
            option.GetComponentInChildren<Text>(true).color = selected ? Ink : White;
        }

        private void BuildLightingOptions(Transform parent, float x, float y, float width, float height)
        {
            const float gap = 6f;
            var cell = (width - 2f * gap) / 3f;
            void Preset(int index, string name, string title, CityLightingRig.TimeOfDay time, RacingHudGraphic.Symbol symbol)
            {
                var button = ActionButton(parent, name, title, x + index * (cell + gap), y, cell, height,
                    () => { CityLightingRig.SetTimeOfDay(time); RefreshSettings(); }, TileColor, White);
                var label = button.GetComponentInChildren<Text>();
                var textHeight = label.fontSize * 1.25f;
                var size = Mathf.Min(23f, height - textHeight - 10f);
                var top = (height - textHeight - size - 2f) * .5f;
                var icon = Shape(button.transform, title + " icon", (cell - size) * .5f, top,
                    size, size, RacingHudGraphic.Shape.Icon, Accent);
                icon.symbol = symbol;
                label.rectTransform.anchoredPosition = new Vector2(0, -(top + size + 2f));
                label.rectTransform.sizeDelta = new Vector2(cell, textHeight);
                _lightingOptions[(int)time] = (button.targetGraphic, label, icon);
            }

            Preset(0, "Day setting", "Day", CityLightingRig.TimeOfDay.Day, RacingHudGraphic.Symbol.Day);
            Preset(1, "Sunset setting", "Sunset", CityLightingRig.TimeOfDay.Sunset, RacingHudGraphic.Symbol.Sunset);
            Preset(2, "Dark mode setting", "Night", CityLightingRig.TimeOfDay.Night, RacingHudGraphic.Symbol.Night);
        }

        private void RefreshLightingOptions()
        {
            var current = CityLightingRig.CurrentTime;
            for (var i = 0; i < _lightingOptions.Length; i++)
            {
                var option = _lightingOptions[i];
                var selected = i == (int)current;
                Color tint = (CityLightingRig.TimeOfDay)i switch
                {
                    CityLightingRig.TimeOfDay.Sunset => CoastalHudTheme.Amber,
                    CityLightingRig.TimeOfDay.Night => new Color32(162, 190, 255, 255),
                    _ => Accent
                };
                option.tile.color = selected ? tint : TileColor;
                option.label.color = selected ? Ink : White;
                option.icon.color = selected ? Ink : tint;
            }
        }

        private Button SettingsOption(Transform parent, string name, string title, float x, float y, float width, float height,
            UnityAction action, out Text state)
        {
            var button = ActionButton(parent,name,title,x,y,width,height,action,TileColor,White,16);
            var titleText = button.GetComponentInChildren<Text>();
            var stateWidth = Mathf.Max(58f, Units(47f));
            titleText.alignment = TextAnchor.MiddleLeft;
            titleText.rectTransform.anchoredPosition = new Vector2(13f,0f);
            titleText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,width-stateWidth-24f);
            state = Label(button.transform,"",width-stateWidth-9f,0f,stateWidth,height,14,Accent,TextAnchor.MiddleRight);
            state.font = _mediumFont;
            return button;
        }

        private void RefreshSettings()
        {
            var available = _session.MotionSteeringAvailable;
            var motionEnabled = _session.MotionSteeringEnabled;
            var centering = _session.MotionSteeringCalibrating;
            var home = _session.Phase == CarCrashHudInput.RunPhase.Home;
            _motionSetting.interactable = available;
            _centerSetting.interactable = motionEnabled && !centering;
            _demoSetting.interactable = home;
            SetText(_motionState, available ? motionEnabled ? "On" : "Off" : "N/A");
            SetText(_steeringState, _session.vehicle.Steering switch
            {
                SteeringFeel.Soft => "Soft",
                SteeringFeel.Sport => "Sport",
                _ => "Normal"
            });
            SetText(_musicState, _session.Soundtrack.MusicEnabled ? "On" : "Off");
            TintSoundtrackOption(_velocitySetting, !_session.Soundtrack.AdaptiveMusic);
            TintSoundtrackOption(_adaptiveSetting, _session.Soundtrack.AdaptiveMusic);
            SetText(_effectsState, _session.Soundtrack.EffectsEnabled ? "On" : "Off");
            RefreshLightingOptions();
            SetText(_weatherState, CoastalDrive.RainEnabled ? "On" : "Off");
            SetText(_demoState, home ? "Replay" : "Home");
            SetText(_settingsHint, _session.MotionSignalLost ? "Tilt signal lost. Use the arrows until it returns."
                : centering ? "Hold your phone steady until the dot turns green."
                : motionEnabled ? "Tilt to test. Tap Center tilt to set your resting position."
                : available ? "Turn on motion steering to tilt. Steering feel also adjusts the arrows."
                : "Use arrows or a keyboard. Tap Steering feel to adjust turn response.");
        }
    }
}

using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView : MonoBehaviour
    {
        private static readonly Color Accent = CoastalHudTheme.Seafoam;
        private static readonly Color White = CoastalHudTheme.Cream;
        private static readonly Color Muted = CoastalHudTheme.Muted;
        private static readonly Color PanelColor = CoastalHudTheme.Panel;
        private static readonly Color Ink = CoastalHudTheme.Ink;
        private static readonly Color Primary = CoastalHudTheme.Coral;
        private static readonly Color TileColor = CoastalHudTheme.Tile;
        private static readonly Color SelectedColor = CoastalHudTheme.Selected;
        private static readonly Color BorderColor = CoastalHudTheme.Border;
        // Trim transparent source padding in the UI while retaining the exact artwork file.
        private static readonly Rect LogoRegion = new(114f / 1774f, 75f / 887f, 1542f / 1774f, 724f / 887f);
        private const float LogoAspect = 1542f / 724f;
        private CarCrashHudInput _session;
        private Texture2D _coastalLogo;
        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _safe;
        private Font _font;
        private Font _displayFont;
        private Font _mediumFont;
        private MovingTrafficObstacle[] _traffic;
        private Rect _lastSafeArea;
        private Vector2Int _lastSize;
        private bool _portrait;
        private bool _compactWide;
        private float _width;
        private float _height;
        private float _displaySpeed;
        private static readonly Color InstrumentGlass = new Color32(10, 21, 37, 226);
        private static readonly Color InstrumentRim = new Color32(171, 208, 237, 63);
        private GameObject _home, _help, _briefing, _showroom, _race, _controls, _pause, _results, _missionResults, _countdown, _map, _missionMap;
        private Text _modeCaption, _scoreCaption;
        private Text _score, _timer, _speed, _gear, _boostLabel, _eventLabel;
        private Text _paintLabel, _countdownText, _impactTitle, _impactScore;
        private Text _vehicleName;
        private Text _courseName, _courseIndex, _courseBrief, _courseMedals, _courseRide, _courseStatus;
        private Text _missionTitle, _missionScore, _missionStatus, _missionBest, _missionSummary, _garageBack, _garageDrive;
        private string _missionResultStatus;
        private Button _startMission, _nextCourse;
        private GameObject _goldLock, _goldHint;
        private readonly Text[] _targetAmounts = new Text[ImpactTargetSpec.Points.Length];
        private RacingHudGraphic _coursePreview, _missionRoute;
        private readonly Text[] _placePins = new Text[CityRoadNetwork.Places.Length];
        private readonly GameObject[] _visitedChecks = new GameObject[CityRoadNetwork.Places.Length];
        private readonly Button[] _rampCards = new Button[StuntRamps.Specs.Length];
        private readonly Text[] _rampTips = new Text[StuntRamps.Specs.Length];
        private GameObject _placeLayer, _rampLayer;
        private Button _placesTab, _rampsTab;
        private bool _cityMapOpen, _showRamps;
        private CanvasGroup _impact;
        private RacingHudGraphic _dial, _radar, _atmosphere, _worldMap;
        private Text _mapStatus;
        private Text _mapPrompt, _mapAction, _mapAdvice, _pauseHeadline, _pauseNote;
        private readonly Button[] _destinations = new Button[CityRoadNetwork.Places.Length];
        private GameObject _eventBacking;
        private RectTransform _boostFill, _damageFill, _streakFill;
        private Graphic _boostButton;
        private HudHoldButton _left, _right, _gas, _brake, _reverse;
        private readonly Graphic[] _swatches = new Graphic[CarCrashHudInput.PaintColors.Length];
        public bool LeftHeld => _left != null && _left.IsHeld;
        public bool RightHeld => _right != null && _right.IsHeld;
        public float? TouchSteering => _left?.SteeringInput;
        public bool GasHeld => _gas != null && _gas.IsHeld;
        public bool BrakeHeld => _brake != null && _brake.IsHeld;
        public bool ReverseHeld => _reverse != null && _reverse.IsHeld;
        public bool HelpVisible => _help != null && _help.activeSelf;
        public void ShowHelp(bool visible) { if (_help != null) _help.SetActive(visible); }

        public void Initialize(CarCrashHudInput session)
        {
            _session = session;
            _font = Resources.Load<Font>("Fonts/Inter-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _mediumFont = Resources.Load<Font>("Fonts/Inter-Medium") ?? _font;
            _displayFont = Resources.Load<Font>("Fonts/Inter-SemiBold") ?? _font;
            _coastalLogo = Resources.Load<Texture2D>("Brand/CoastalCircuit");
            _traffic = FindObjectsByType<MovingTrafficObstacle>(FindObjectsSortMode.None);
            var ui = new GameObject("Racing UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvas = ui.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 50;
            _scaler = ui.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.matchWidthOrHeight = 1f;
            if (EventSystem.current == null)
            {
                var events = new GameObject("Racing Input", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(ui.transform, false);
            }
            RebuildLayout();
        }

        private void Update()
        {
            if (_canvas != null && (_lastSize.x != Screen.width || _lastSize.y != Screen.height || _lastSafeArea != Screen.safeArea))
                RebuildLayout();
            if (SettingsVisible) RefreshSettings();
            if (_home.activeSelf && (_shownTime != CityLightingRig.CurrentTime || _homeDay != System.DateTime.UtcNow.Date))
                RefreshHome();
            if (_page == Page.Rewards && _hubDay != CoastDaily.Today) OpenRewards();
            StepPremiumVideo();
            TickGarageRental();
        }

        private void RebuildLayout()
        {
            var paletteWasVisible = _garagePalette != null && _garagePalette.activeInHierarchy;
            var promptWasVisible = GaragePromptVisible;
            var helpWasVisible = HelpVisible;
            var settingsWasVisible = SettingsVisible;
            ReleaseControls();
            if (_safe != null)
            {
                _safe.gameObject.SetActive(false);
                Destroy(_safe.gameObject);
            }
            _lastSize = new Vector2Int(Screen.width, Screen.height);
            _lastSafeArea = Screen.safeArea;
            _portrait = Screen.width < Screen.height * 1.4f;
            _compactWide = !_portrait && Screen.height < 540;
            _scaler.referenceResolution = _portrait ? new Vector2(480f, 900f) : new Vector2(1280f, _compactWide ? 480f : 720f);
            _safe = new GameObject("Safe area", typeof(RectTransform)).GetComponent<RectTransform>();
            _safe.SetParent(_canvas.transform, false);
            _safe.anchorMin = new Vector2(Screen.safeArea.xMin / Screen.width, Screen.safeArea.yMin / Screen.height);
            _safe.anchorMax = new Vector2(Screen.safeArea.xMax / Screen.width, Screen.safeArea.yMax / Screen.height);
            _safe.offsetMin = _safe.offsetMax = Vector2.zero;
            // The CanvasScaler may not have applied the new reference size yet after rotation.
            var scale = Screen.height / _scaler.referenceResolution.y;
            _width = _lastSafeArea.width / scale;
            _height = _lastSafeArea.height / scale;

            _atmosphere = Shape(_safe, "Edge shading", 0, 0, _width, _height, RacingHudGraphic.Shape.Atmosphere,
                new Color(.015f, .038f, .035f, .42f));
            _home = Group(_safe, "Home screen");
            BuildHome(_home.transform);
            _briefing = Group(_safe, "Mission briefing");
            BuildBriefing(_briefing.transform);
            _showroom = Group(_safe, "Live garage");
            BuildShowroom(_showroom.transform);
            _race = Group(_safe, "Driving telemetry");
            BuildRace(_race.transform);
            _countdown = Group(_safe, "Starting lights");
            var light = Shape(_countdown.transform, "Countdown lens", _width * .5f - 61, _height * .39f - 61,
                122, 122, RacingHudGraphic.Shape.Circle, PanelColor);
            light.strokeWidth = 3f;
            light.borderColor = Accent;
            _countdownText = Label(light.transform, "3", 0, 3, 122, 83, 64, Accent, TextAnchor.MiddleCenter);
            FitLine(Label(light.transform, "HOLD GAS", 9, 80, 104, 21, 12, White, TextAnchor.MiddleCenter), 10);
            _pause = Group(_safe, "Pause menu");
            BuildPause(_pause.transform);
            _results = Group(_safe, "Run results");
            BuildResults(_results.transform);
            _missionResults = Group(_safe, "Impact Run results");
            BuildMissionResults(_missionResults.transform);
            _timeTrialResults = Group(_safe, "Time trial results");
            BuildTrialResults(_timeTrialResults.transform);
            BuildCareerReport();
            _map=Group(_safe,"Explore city map");BuildCityMap(_map.transform);
            _missionMap = Group(_safe, "Mission route map");
            BuildMissionMap(_missionMap.transform);
            _help = Group(_safe, "Driving guide");
            BuildHelp(_help.transform);
            _help.SetActive(helpWasVisible);
            _settings = Group(_safe, "Driving settings");
            BuildSettings(_settings.transform);
            ShowSettings(settingsWasVisible);
            BuildDrivingDemoHud();
            if (HubVisible) DrawHub();
            if (PremiumVideoVisible) BuildPremiumOverlay();
            RefreshPaint();
            RefreshVehicle();
            RefreshPhase();
            if (paletteWasVisible && _showroom.activeSelf) ShowGaragePalette(true);
            if (promptWasVisible && _pause.activeSelf) ShowGaragePrompt();
        }

        private void BuildBriefing(Transform root)
        {
            Dim(root);
            var w = Mathf.Min(_width - 30, 860);
            var h = Mathf.Min(_height - 30, _portrait ? 690 : 500);
            const float pad = 22f;
            var panel = Shape(root, "Course card", (_width - w) * .5f, (_height - h) * .5f, w, h, RacingHudGraphic.Shape.Panel, PanelColor);
            _courseMode = Label(panel.transform, "IMPACT RUN", pad, 17, w - 156, 28, 16, Accent);
            _courseMode.font = _mediumFont;
            _courseIndex = Label(panel.transform, "", w - 188, 19, 62, 42, 15, Muted, TextAnchor.MiddleCenter);
            IconAction(panel.transform, "Previous course", "", RacingHudGraphic.Symbol.ArrowLeft, w - 121, 19, 44, 42, () => _session.ChangeCourse(-1));
            IconAction(panel.transform, "Next course preview", "", RacingHudGraphic.Symbol.ArrowRight, w - 69, 19, 44, 42, () => _session.ChangeCourse(1));
            _courseName = Label(panel.transform, "", pad, 56, w - pad * 2, 54, _portrait ? 34 : 41, White);

            var infoWidth = _portrait ? w - pad * 2 : w * .51f - pad;
            var mapX = _portrait ? pad : infoWidth + 2 * pad;
            var mapY = _portrait ? 227 : 120;
            var mapWidth = _portrait ? infoWidth : w - mapX - pad;
            var mapHeight = _portrait ? Mathf.Max(95, h - 470) : h - 244;
            _coursePreview = Shape(panel.transform, "Course preview map", mapX, mapY, mapWidth, mapHeight,
                RacingHudGraphic.Shape.CoursePreview, Ink);
            _courseBrief = Label(panel.transform, "", pad, 116, infoWidth, 66, 17, Muted, TextAnchor.UpperLeft);
            _courseInstruction = Label(panel.transform, "Smash marked obstacles. Cross the finish to bank your score.", pad, _portrait ? 183 : 179,
                infoWidth, 44, 16, White, TextAnchor.UpperLeft);

            var statsY = _portrait ? mapY + mapHeight + 13 : 231;
            _courseMedals = Label(panel.transform, "", pad, statsY, infoWidth, 32, 14, Accent);
            _coursePointsHelp = Label(panel.transform, "Cones 10  /  Crates 25  /  Barriers 50\nStreetlights 100  /  Wrecks 200", pad, statsY + 36,
                infoWidth, 44, 13, Muted, TextAnchor.UpperLeft);
            _dailyTrialButton = ActionButton(panel.transform, "Daily trial", "Daily trial", pad, statsY + 37,
                Mathf.Min(infoWidth, 188f), 39, _session.ToggleDailyTrial, TileColor, White, 14);
            _courseRide = Label(panel.transform, "", pad, statsY + 84, infoWidth, 24, 15, White);
            _courseStatus = Label(panel.transform, "", pad, statsY + 111, _portrait ? infoWidth : w - pad * 2,
                26, 14, Muted);

            var controlsY = h - 60;
            var buttonWidth = (w - pad * 2 - 16) / 3;
            ActionButton(panel.transform, "Briefing home", "Home", pad, controlsY, buttonWidth, 44, _session.ReturnHome, PanelColor, White);
            ActionButton(panel.transform, "Mission vehicle", "Change car", pad + buttonWidth + 8, controlsY, buttonWidth, 44, _session.OpenGarage, PanelColor, White);
            _startMission = IconAction(panel.transform, "Start mission", "Start run", RacingHudGraphic.Symbol.Play,
                pad + (buttonWidth + 8) * 2, controlsY, buttonWidth, 44, _session.BeginRun, true);
        }

        public void RefreshBriefing()
        {
            var course = _session.SelectedCourse;
            var trial = _session.IsTrial;
            SetText(_courseMode, trial ? "RACE MODE" : "IMPACT RUN");
            SetText(_courseInstruction, "Smash marked obstacles. Cross the finish to bank your score.");
            _coursePointsHelp.gameObject.SetActive(!trial);
            _dailyTrialButton.gameObject.SetActive(trial);
            SetText(_startMission.GetComponentInChildren<Text>(), trial ? "Start race" : "Start run");
            if (trial)
            {
                RefreshTrialBriefing(course);
                return;
            }
            SetText(_courseName, course.Name);
            SetText(_courseIndex, $"{System.Array.IndexOf(ImpactCourse.Catalog, course) + 1} / {ImpactCourse.Catalog.Length}");
            SetText(_courseBrief, course.Brief);
            SetText(_courseMedals, $"Bronze {course.Bronze}  /  Silver {course.Silver}  /  Gold {course.Gold}");
            var car = _session.Garage != null ? _session.Garage.Current : null;
            SetText(_courseRide, "Your car  /  " + (car == null ? "Roadbreaker GT" : TitleCase(car.displayName)));
            var checks = $"{course.Gates.Length - 1} checkpoints";
            var pace = course.TimeLimit > 0 ? $"{course.TimeLimit}s limit" : "Finish-line scoring";
            var best = ImpactCareer.Best(course);
            var previous = System.Array.IndexOf(ImpactCourse.Catalog, course) - 1;
            var status = _session.CourseUnlocked ? $"{checks}  /  {pace}" + (best > 0 ? $"  /  Best {best:N0}" : "")
                : $"Finish {ImpactCourse.Catalog[previous].Name} to unlock";
            SetText(_courseStatus, status);
            _startMission.interactable = _session.CourseUnlocked;
            _coursePreview.previewCourse = course;
            _coursePreview.SetVerticesDirty();
        }

        private void BuildHelp(Transform root)
        {
            Dim(root);
            var w=Mathf.Min(_width-40,510f);var h=Mathf.Min(_height-32,570);
            var panel=Shape(root,"Driving guide panel",(_width-w)*.5f,(_height-h)*.5f,w,h,RacingHudGraphic.Shape.Panel,PanelColor);
            Chip(panel.transform,"Quick start",26,24,122,TileColor,Accent);
            Label(panel.transform,"Take the wheel.",26,76,w-52,48,32,White);
            var controls = Application.isMobilePlatform
                ? "Hold Gas during the countdown.\nSlide between the arrows to steer.\nMove inward for a gentler turn or use tilt.\nSlide to Brake to stop. Rev backs up.\nTap Nitro to boost or Map to explore.\nTap the reset arrow by Pause to recover."
                : _compactWide
                    ? "W  Drive     A / D  Steer     Q  Reverse\nSpace  Brake     B  Nitro     C  Camera\nM  City map     R  Unstuck     P  Pause"
                    : "W / Up            Accelerate\nA / D                Steer\nQ / Rev             Reverse\nS / Space          Brake\nB                        Nitro\nC                        Camera\nM                       City map\nR                        Unstuck";
            Label(panel.transform,controls,28,_compactWide ? 138 : 146,w-56,_compactWide ? 100 : 250,PixelFont(16,14),White);
            FitLine(Label(panel.transform,"Hit ramps at 35+ km/h. Police arrive 5s after a smash. Every 12s in sight adds a star. Leave red lanes to dodge rams. At 3+ stars, brake to dodge gunfire. Teal rings remove a star. Hide or pull 65 m ahead for 5s to escape.",28,h-153,w-56,76,14,Muted),11);
            ActionButton(panel.transform,"Close driving guide","Let's drive",26,h-72,w-52,48,()=>ShowHelp(false),Primary,Ink,16);
        }

        private void BuildShowroom(Transform root)
        {
            _garageStockView = Group(root, "Garage vehicle picker");
            BuildGarageCatalog(_garageStockView.transform);
            BuildCustomization(root);
        }

        private void BuildRace(Transform root)
        {
            var pad = _portrait ? 14f : 22f;
            var right = _width - pad;
            const float top = 14f, gap = 8f, keyGap = 5f;
            var available = _width - 2f * pad;
            var mobile = Application.isMobilePlatform;
            var roomy = mobile && !_portrait && !_compactWide;
            var key = Mathf.Clamp((available - 184f) * .25f, 34f, roomy ? 58f : 46f);
            var keyHeight = Mathf.Max(roomy ? 60f : 46f, Units(40));
            var actionsX = right - 4 * key - 3 * keyGap;
            var panelWidth = Mathf.Min(Mathf.Max(214f,Units(158f)), actionsX - pad - gap);
            var headerHeight = Mathf.Max(52f, keyHeight);
            var column = panelWidth * .5f;
            var panel = Shape(root, "Drive status card", pad, top, panelWidth, headerHeight, RacingHudGraphic.Shape.Panel, InstrumentGlass);
            panel.borderColor = InstrumentRim;
            panel.cornerRadius = 13;
            float captionHeight = Mathf.Max(17f, (headerHeight - 10f) * .39f);
            float valueY = 4f + captionHeight;
            float valueHeight = headerHeight - valueY - 4f;
            _modeCaption = FitLine(Label(panel.transform, "", 10, 4, column - 15, captionHeight, 12, Accent), 10);
            _timer = FitLine(Label(panel.transform, "00:00", 10, valueY, column - 15, valueHeight, 21, White), 10);
            Solid(panel.transform, "Score divider", column, 11, 1, headerHeight - 22, BorderColor);
            _scoreCaption = FitLine(Label(panel.transform, "", column + 9, 4, column - 16, captionHeight, 12, Muted), 10);
            _score = FitLine(Label(panel.transform, "0", column + 9, valueY, column - 16, valueHeight, 21, White), 12);
            _streakFill = Meter(panel.transform, "Streak time", column + 9, headerHeight - 6, column - 20, 2, CoastalHudTheme.Amber);

            var actionY = top + (headerHeight - keyHeight) * .5f;
            var tray = Shape(root, "Drive tools", actionsX, actionY, right - actionsX, keyHeight, RacingHudGraphic.Shape.Panel, InstrumentGlass);
            tray.cornerRadius = 13;
            tray.borderColor = InstrumentRim;
            var step = (right - actionsX) * .25f;
            void Tool(int index, string name, RacingHudGraphic.Symbol icon, UnityAction action)
            {
                var button = IconAction(tray.transform, name, "", icon, step * index, 0, step, keyHeight, action);
                var surface = (RacingHudGraphic)button.targetGraphic;
                surface.color = index == 3 ? new Color(.5f,.84f,1f,.12f) : Color.clear;
                surface.strokeWidth = 0;
                if (index > 0)
                    Solid(tray.transform, "Separator", step * index, keyHeight * .3f, 1, keyHeight * .4f, InstrumentRim);
            }
            Tool(0, "Change camera", RacingHudGraphic.Symbol.Camera, _session.CycleCamera);
            Tool(1, "Open city map", RacingHudGraphic.Symbol.Map, _session.ToggleMap);
            Tool(2, "Recover vehicle", RacingHudGraphic.Symbol.Recover, _session.RecoverVehicle);
            Tool(3, "Pause", RacingHudGraphic.Symbol.Pause, _session.PauseRun);

            var controlHeight = roomy ? 96f : mobile ? 74f : 62f;
            var controlY = _height - controlHeight - (mobile ? 14f : 26f);
            var cardWidth = Mathf.Min(_portrait ? 112f : 138f, available * .285f);
            var cardHeight = _portrait || _compactWide ? 76f : 88f;
            var cardY = controlY - cardHeight - 12;
            var mapCard = Shape(root, "Navigation widget", pad, cardY, cardWidth, cardHeight, RacingHudGraphic.Shape.Panel, InstrumentGlass);
            mapCard.borderColor = InstrumentRim;
            mapCard.cornerRadius = 13;
            _radar = Shape(mapCard.transform, "Live city minimap", 4, 3, cardWidth - 8, cardHeight - 21, RacingHudGraphic.Shape.Radar, Ink);
            _radar.strokeWidth = 0;
            _radar.player = _session.vehicle.transform;
            _radar.navigation = _session.Navigation;
            _radar.mission = _session.Mission;
            _radar.traffic = _traffic;
            _radar.competition = _session.Competition;
            var network = FindFirstObjectByType<CityRoadNetwork>();
            _radar.cityBuildings = network != null
                ? System.Array.FindAll(network.GetComponentsInChildren<BoxCollider>(), box => box.bounds.size.y > 4)
                : System.Array.Empty<BoxCollider>();
            Glyph(mapCard.transform, RacingHudGraphic.Symbol.Shield, 8, cardHeight - 17, 13, White);
            _damageFill = Meter(mapCard.transform, "Body integrity", 25, cardHeight - 12, cardWidth - 36, 4, Accent);

            // Match the minimap footprint and leave the centre of the road clear.
            var speedX = right - cardWidth;
            _dial = Shape(root, "Digital driving instruments", speedX, cardY, cardWidth, cardHeight,
                RacingHudGraphic.Shape.Gauge, InstrumentGlass);
            _dial.cornerRadius = 13;
            _dial.borderColor = InstrumentRim;
            var gearWidth = Mathf.Clamp(cardWidth * .24f, 22, 31);
            _speed = FitLine(Label(_dial.transform, "0", 5, 15, cardWidth - gearWidth - 14, cardHeight - 34,
                _portrait ? 36 : 42, White, TextAnchor.MiddleCenter), 18);
            FitLine(Label(_dial.transform, "km/h", 5, cardHeight - 22, cardWidth - gearWidth - 14, 17, 12, Muted, TextAnchor.MiddleCenter), 10);
            var gearBox = Shape(_dial.transform, "Gear", cardWidth - gearWidth - 9, (cardHeight - gearWidth) * .5f + 5,
                gearWidth, gearWidth, RacingHudGraphic.Shape.Panel, new Color(.2f,.53f,.57f,.38f));
            gearBox.cornerRadius = 6;
            gearBox.borderColor = new Color(Accent.r, Accent.g, Accent.b, .5f);
            _gear = FitLine(Label(gearBox.transform, "N", 0, 0, gearWidth, gearWidth, 16, Accent, TextAnchor.MiddleCenter), 12);

            _controls = Group(root, "Touch driving controls");
            var controls = _controls.transform;
            var controlWidth = (_width - 2 * pad - gap * 4) / 5;
            if (!_portrait) controlWidth = Mathf.Min(controlWidth, mobile ? (_compactWide ? 88f : 116f) : 78f);
            var rowWidth = 5 * controlWidth + 4 * gap;
            var steerX = _portrait || mobile ? pad : (_width - rowWidth) * .5f;
            var pedalX = mobile && !_portrait ? right - 3 * controlWidth - 2 * gap : steerX + (controlWidth + gap) * 2;
            var gripColor = new Color32(10, 21, 37, 251);
            _left = HoldButton(controls, "Steer left", "", steerX, controlY, controlWidth, controlHeight, gripColor);
            _right = HoldButton(controls, "Steer right", "", steerX + controlWidth + gap, controlY, controlWidth, controlHeight, gripColor);
            var arrow = Mathf.Min(controlHeight * .51f, controlWidth * .52f);
            var arrowY = (controlHeight - arrow) * .5f - 4f;
            Glyph(_left.transform, RacingHudGraphic.Symbol.SteerLeft, (controlWidth - arrow) * .5f, arrowY, arrow, White);
            Glyph(_right.transform, RacingHudGraphic.Symbol.SteerRight, (controlWidth - arrow) * .5f, arrowY, arrow, White);
            _steeringDot = SteeringTrack(controls, steerX + 13f, controlY + controlHeight - 10f, 2 * controlWidth + gap - 26f);
            _reverse = HoldButton(controls, "Reverse pedal", "Rev", pedalX, controlY, controlWidth, controlHeight, gripColor, 16);
            _brake = HoldButton(controls, "Brake pedal", "Brake", pedalX + controlWidth + gap, controlY, controlWidth, controlHeight,
                new Color32(50, 34, 47, 251), 16);
            _gas = HoldButton(controls, "Accelerator pedal", "Gas", pedalX + (controlWidth + gap) * 2, controlY, controlWidth, controlHeight, Primary, 19);
            _left.PairSteering(_right);
            _gas.LinkPedals(_brake, _reverse, gap);
            if (!mobile)
            {
                _left.ShowKeyPress(KeyCode.A, KeyCode.LeftArrow);
                _right.ShowKeyPress(KeyCode.D, KeyCode.RightArrow);
                _gas.ShowKeyPress(KeyCode.W, KeyCode.UpArrow);
                _brake.ShowKeyPress(KeyCode.S, KeyCode.DownArrow);
                _reverse.ShowKeyPress(KeyCode.Q);
            }
            _brake.activeColor = new Color32(169, 42, 51, 255);
            _gas.GetComponentInChildren<Text>().color = Ink;
            foreach (var control in new[] { _left, _right, _reverse, _brake, _gas })
            {
                var edge = control.GetComponent<RacingHudGraphic>();
                edge.cornerRadius = 15;
                edge.borderColor = control == _brake ? new Color(1f,.53f,.46f,.7f) : InstrumentRim;
                if (control == _left || control == _right)
                {
                    // Include the centre strip without encroaching on the pedals.
                    edge.raycastPadding = new Vector4(-gap * .5f, -12f, -gap * .5f, -8f);
                    continue;
                }
                var grip = control == _gas ? Ink : control == _brake ? Primary : Muted;
                var label = control.GetComponentInChildren<Text>();
                FitLine(label, 12);
                label.rectTransform.anchoredPosition += Vector2.up * 3;
                for (var i = -1; i <= 1; i++)
                    Solid(control.transform, "Pedal grip", controlWidth * .5f + i * 10 - 4, controlHeight - 13, 8, 2.5f, grip);
            }
            _gas.activeColor = CoastalHudTheme.Amber;
            var nitroHeight = Mathf.Max(52f, Units(40));
            var verticalBoost = _width < 760f;
            var nitroWidth = verticalBoost ? cardWidth : _compactWide ? 94f : 110f;
            var nitroX = verticalBoost ? speedX : speedX - nitroWidth - 10;
            var nitroY = verticalBoost ? cardY - nitroHeight - 8 : cardY + cardHeight - nitroHeight;
            var nitro = IconAction(controls, "Nitro boost", "Nitro", RacingHudGraphic.Symbol.Bolt, nitroX, nitroY, nitroWidth, nitroHeight, _session.ActivateBoost);
            _boostButton = nitro.targetGraphic;
            ((RacingHudGraphic)_boostButton).borderColor = new Color(1f,.75f,.4f,.6f);
            _boostLabel = FitLine(nitro.GetComponentInChildren<Text>(), 11);
            _boostLabel.rectTransform.anchoredPosition += new Vector2(0, 3);
            _boostFill = Meter(nitro.transform, "Nitro charge", 12, nitroHeight - 9, nitroWidth - 24, 3, CoastalHudTheme.Amber);
            if (!_portrait && !mobile)
                Label(controls, "W  Gas     A / D  Steer     S  Brake     Q  Reverse     B  Nitro     M  Map     P  Pause", _width * .5f - 310, _height - 23, 620, 20, 12, Muted, TextAnchor.MiddleCenter);

            var middle = actionsX - (pad + panelWidth) - 24;
            var stack = _portrait || middle < 272;
            var eventWidth = Mathf.Min(stack ? available : middle, 486);
            var eventY = stack ? top + headerHeight + 7 : top;
            var eventCenter = stack ? _width * .5f : (pad + panelWidth + actionsX) * .5f;
            BuildLiveProgress(root, eventCenter, eventWidth, eventY);
            var impactRoot = Group(root, "Impact feedback");
            _impact = impactRoot.AddComponent<CanvasGroup>();
            _impact.alpha = 0;
            var impactWidth = Mathf.Min(panelWidth, 214);
            var badge = Shape(impactRoot.transform, "Hit receipt", pad, stack ? eventY + 66 : top + headerHeight + 6,
                impactWidth, 32, RacingHudGraphic.Shape.Panel, NightPanel);
            _impactTitle = FitLine(Label(badge.transform, "Impact", 9, 0, impactWidth * .6f - 10, 32, 13, White), 10);
            _impactScore = FitLine(Label(badge.transform, "+0", impactWidth * .6f, 0, impactWidth * .4f - 10, 32, 17,
                CoastalHudTheme.Amber, TextAnchor.MiddleRight), 11);
        }

        private GameObject _pauseCard, _garagePrompt;
        private Text _promptTitle, _repairLabel;
        private Button _garageButton;
        internal bool GaragePromptVisible => _garagePrompt != null && _garagePrompt.activeInHierarchy;

        private void ShowGaragePrompt()
        {
            if (_session.IsDuel) return;
            var title = _session.InCareer ? _session.Goal.Title :
                _session.TrackingDaily ? _session.TrackedGoal.Title :
                _session.DrivingDemoActive ? "Driving demo" :
                _session.IsMission ? _session.SelectedCourse.Name : "Free Drive";
            SetText(_promptTitle, title);
            _pauseCard.SetActive(false);
            _garagePrompt.SetActive(true);
        }

        internal void CloseGaragePrompt()
        {
            _garagePrompt.SetActive(false);
            _pauseCard.SetActive(true);
        }

        private void BuildPause(Transform root)
        {
            Dim(root);var w=Mathf.Min(_width-40,420);var h=440f;
            var panel=Shape(root,"Pause panel",(_width-w)*.5f,(_height-h)*.5f,w,h,RacingHudGraphic.Shape.Panel,PanelColor);
            _pauseCard = panel.gameObject;
            Chip(panel.transform,"On pause",26,25,110,TileColor,Accent);
            var settingsWidth = Mathf.Max(112, Units(112));
            ActionButton(panel.transform,"Pause settings","Settings",w-26-settingsWidth,24,settingsWidth,42,()=>ShowSettings(true),PanelColor,White,14);
            _pauseHeadline = FitLine(Label(panel.transform,"",26,81,w-52,46,31,White),17);
            _pauseNote = FitLine(Label(panel.transform,"",26,135,w-52,34,15,Muted),11);
            IconAction(panel.transform,"Resume driving","Keep driving",RacingHudGraphic.Symbol.Play,26,192,w-52,56,_session.ResumeRun,true);
            _repairLabel = ActionButton(panel.transform,"Recover and resume","Unstuck",26,266,(w-64)*.5f,46,
                _session.RecoverVehicle,PanelColor,White,15).GetComponentInChildren<Text>();
            _garageButton = ActionButton(panel.transform,"Return to garage","Garage",38+(w-64)*.5f,266,(w-64)*.5f,46,
                ShowGaragePrompt,PanelColor,White,15);
            ActionButton(panel.transform,"Pause to home","Home",26,324,(w-64)*.5f,46,_session.ReturnHome,PanelColor,White,15);
            ActionButton(panel.transform,"End driving session","End drive",38+(w-64)*.5f,324,(w-64)*.5f,46,_session.EndSession,PanelColor,Muted,15);
            if (!Application.isMobilePlatform)
                Label(panel.transform,"P / Esc to resume",26,397,w-52,20,12,Muted,TextAnchor.MiddleCenter);

            var prompt = Shape(root, "Garage restart prompt", (_width-w)*.5f, (_height-316)*.5f,
                w, 316, RacingHudGraphic.Shape.Panel, NightPanel).transform;
            _garagePrompt = prompt.gameObject;
            _promptTitle = FitLine(Label(prompt, "", 22, 18, w-44, 30, 16, Accent), 11);
            FitLine(Label(prompt, "Change cars?", 22, 56, w-44, 40, 28, Frost), 18);
            FitLine(Label(prompt, "Opening the garage ends this attempt.\nDrive again to start from the beginning.",
                22, 104, w-44, 55, 16, Mist), 12);
            HubButton(prompt, "Resume current run", "Keep driving", 22, 176, w-44, 54, _session.ResumeRun, true);
            HubButton(prompt, "Confirm garage restart", "Change car and restart", 22, 242, w-44, 50, _session.ReturnToShowroom);
            _garagePrompt.SetActive(false);
        }

        private void BuildResults(Transform root)
        {
            Dim(root);var w=Mathf.Min(_width-40,460);var h=_compactWide ? 444f : 510f;var sy=h/510f;
            var panel=Shape(root,"Results panel",(_width-w)*.5f,(_height-h)*.5f,w,h,RacingHudGraphic.Shape.Panel,PanelColor);
            FitLine(Label(panel.transform,"Drive complete",26,27*sy,w-52,23,13,Accent),10).name="Result status";
            Label(panel.transform,"Free Drive",26,57*sy,w-52,45,32,White);
            FitLine(Label(panel.transform,"",26,107*sy,w-52,24,15,CoastalHudTheme.Amber),12).name="Streak bonus";
            FitLine(Label(panel.transform,"",26,134*sy,w-52,22,13,Muted),10).name="Run highlights";
            Label(panel.transform,"0",24,164*sy,w-48,67,55,White).name="Final score";
            var columns=(w-52)/3;
            var titles=new[]{"Total hits","Best streak","Top km/h"};var names=new[]{"Final hits","Final chain","Final speed"};
            for(var i=0;i<3;i++)
            {
                Label(panel.transform,titles[i],26+columns*i,259*sy,columns,22,12,Muted);
                Label(panel.transform,"0",26+columns*i,290*sy,columns,40,27,White).name=names[i];
            }
            IconAction(panel.transform,"Retry run","One more drive",RacingHudGraphic.Symbol.ArrowRight,26,368*sy,w-52,56,_session.RestartRun,true);
            ActionButton(panel.transform,"Garage after run","Garage",26,442*sy,(w-64)*.5f,44,_session.ReturnToShowroom,PanelColor,White,15);
            ActionButton(panel.transform,"Results to home","Home",38+(w-64)*.5f,442*sy,(w-64)*.5f,44,_session.ReturnHome,PanelColor,White,15);
        }

        private void BuildMissionResults(Transform root)
        {
            Dim(root);
            var w = Mathf.Min(_width - 28, 590);
            var h = Mathf.Min(_height - 24, _portrait ? 575 : 481);
            const float pad = 22f;
            var panel = Shape(root, "Mission results card", (_width - w) * .5f, (_height - h) * .5f, w, h,
                RacingHudGraphic.Shape.Panel, PanelColor);
            var playGames = _session.PlayGames.Available;
            _missionTitle = Label(panel.transform, "", pad, 17, w - (playGames ? 150 : 44), 31, 22, White);
            if (playGames)
                ActionButton(panel.transform, "Play Games achievements", "Awards", w - 115, 14, 93, 40,
                    _session.ShowAchievements, PanelColor, White);
            _missionStatus = Label(panel.transform, "", pad, 53, w - 44, 26, 15, Accent);
            _missionScore = Label(panel.transform, "", pad, 77, w * .61f - pad, 61, 47, White);
            _missionBest = Label(panel.transform, "", w * .62f, 87, w * .38f - pad, 46, 15, Muted, TextAnchor.MiddleRight);
            Rule(panel.transform, pad, 150, w - pad * 2);
            _missionSummary = Label(panel.transform, "", pad, 156, w - pad * 2, 26, 14, Muted);
            var rowHeight = _portrait ? 37 : 26;
            for (var i = 0; i < _targetAmounts.Length; i++)
            {
                var y = 193 + i * rowHeight;
                Label(panel.transform, ImpactTargetSpec.Labels[i], pad, y, w * .45f, 23, 15, White);
                _targetAmounts[i] = Label(panel.transform, "", w * .50f, y, w * .50f - pad, 23, 15, Muted, TextAnchor.MiddleRight);
            }

            var actionY = h - 110;
            var half = (w - pad * 2 - 10) * .5f;
            IconAction(panel.transform, "Retry mission", "Retry", RacingHudGraphic.Symbol.Recover, pad, actionY, half, 44, _session.RestartRun, true);
            _nextCourse = IconAction(panel.transform, "Next mission", "Next course", RacingHudGraphic.Symbol.ArrowRight,
                pad + half + 10, actionY, half, 44, _session.NextCourse);
            var buttonWidth = (w - pad * 2 - (playGames ? 16 : 8)) / (playGames ? 3 : 2);
            ActionButton(panel.transform, "Mission results garage", "Garage", pad, h - 58, buttonWidth, 42,
                () => LeaveCompletedRun(_session.ReturnToShowroom), PanelColor, White);
            ActionButton(panel.transform, "Mission results home", "Home", pad + buttonWidth + 8, h - 58, buttonWidth, 42,
                () => LeaveCompletedRun(_session.ReturnHome), PanelColor, White);
            if (playGames)
                ActionButton(panel.transform, "Mission leaderboard", "Ranks", pad + (buttonWidth + 8) * 2, h - 58, buttonWidth, 42,
                    _session.ShowLeaderboard, PanelColor, White);
        }

        private void RefreshMissionResults()
        {
            var mission = _session.Mission;
            var medal = mission.Completed ? mission.Course.Medal(mission.Score) : "";
            SetText(_missionTitle, mission.Course.Name);
            _missionResultStatus = mission.Completed ? medal + (_session.NewBest ? "  /  New personal best" : "  /  Course complete")
                : mission.TimedOut ? "Time expired  /  Finish to bank your score" : "Run ended  /  Finish to bank your score";
            _missionResultStatus += "   /   "+_session.Earnings;
            FitLine(_missionStatus,11);
            SetText(_missionStatus, _missionResultStatus);
            _missionStatus.color = medal == "Gold" ? new Color(1f, .77f, .32f) : Accent;
            SetText(_missionScore, $"{mission.Score:N0}");
            SetText(_missionBest, $"Personal best\n{_session.BestScore:N0} pts");
            var seconds = Mathf.FloorToInt(_session.ElapsedSeconds);
            SetText(_missionSummary, $"{mission.Hits} targets  /  {mission.PassedCheckpoints}/{mission.CheckpointCount} checkpoints  /  {seconds / 60:00}:{seconds % 60:00}");
            for (var i = 0; i < _targetAmounts.Length; i++)
            {
                var hits = mission.HitsOf((ImpactTargetKind)i);
                SetText(_targetAmounts[i], $"{hits}  ×  {ImpactTargetSpec.Points[i]}  =  {hits * ImpactTargetSpec.Points[i]:N0} pts");
            }
            SetText(_nextCourse.GetComponentInChildren<Text>(), mission.Completed && _session.NextCourseUnlocked ? "Next course" : "Courses");
        }

        private void LeaveCompletedRun(UnityAction leave)
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (_session.Phase == CarCrashHudInput.RunPhase.Results && _session.Mission.Completed)
                iOSAppServices.FinishedRun();
#endif
            leave();
        }

        private void BuildMissionMap(Transform root)
        {
            Dim(root);
            var w = Mathf.Min(_width - 32, 660);
            var h = Mathf.Min(_height - 24, 720);
            var panel = Shape(root, "Course route panel", (_width - w) * .5f, (_height - h) * .5f, w, h, RacingHudGraphic.Shape.Panel, PanelColor);
            Label(panel.transform, "Course route", 21, 13, w - 42, 44, 29, White);
            _missionRoute = Shape(panel.transform, "Course live route", 21, 65, w - 42, h - 133, RacingHudGraphic.Shape.CoursePreview,
                Ink);
            _missionRoute.player = _session.vehicle.transform;
            _missionRoute.mission = _session.Mission;
            _missionRoute.competition = _session.Competition;
            IconAction(panel.transform, "Close mission map", "Keep driving", RacingHudGraphic.Symbol.ArrowRight, 21, h - 56, w - 42, 42,
                _session.CloseMap, true);
        }

        private void BuildCityMap(Transform root)
        {
            Dim(root);
            float w = Mathf.Min(_width - 32, 1100), h = Mathf.Min(_height - 32, 860);
            var panel = Shape(root, "City map panel", (_width - w) * .5f, (_height - h) * .5f, w, h,
                RacingHudGraphic.Shape.Panel, PanelColor).transform;
            var compact = _compactWide;
            FitLine(Label(panel, "Explore Elysian", 24, compact ? 11 : 17, w - 48, 41, compact ? 26 : 32, White), 20);
            _mapStatus = FitLine(Label(panel, "", 24, compact ? 52 : 64, w - 48, 27, 15, Muted), 12);
            const float mapX = 24, gap = 8;
            var mapY = compact ? 90 : 106;
            var mapW = _portrait ? w - 48 : w * .47f;
            var tabHeight = Mathf.Max(44, MinimumButtonHeight);
            var choiceHeight = Mathf.Max(_portrait ? 68 : compact ? 52 : 91, MinimumButtonHeight);
            var bottom = h - Mathf.Max(48, MinimumButtonHeight) - 20;
            var choicesY = _portrait ? bottom - 16 - 3 * choiceHeight - 2 * gap : mapY + tabHeight + 12;
            var tabY = choicesY - tabHeight - 12;
            var mapH = (_portrait ? tabY - 14 : bottom - 22) - mapY;
            _worldMap = Shape(panel, "Full city road map", mapX, mapY, mapW, mapH, RacingHudGraphic.Shape.CityMap, Ink);
            _worldMap.player = _session.vehicle.transform;
            _worldMap.navigation = _session.Navigation;
            _worldMap.cityBuildings = _radar.cityBuildings;
            _worldMap.competition = _session.Competition;

            var choicesX = _portrait ? 24 : mapX + mapW + 24;
            var choicesW = w - choicesX - 24;
            var half = (choicesW - gap) * .5f;
            _placesTab = ActionButton(panel, "Map places", "Places", choicesX, tabY, half, tabHeight,
                () => ShowMapLayer(false), TileColor, White);
            _rampsTab = ActionButton(panel, "Map ramps", "Stunt ramps", choicesX + half + gap, tabY, half, tabHeight,
                () => ShowMapLayer(true), TileColor, White);
            FitLine(_placesTab.GetComponentInChildren<Text>(), 11);
            FitLine(_rampsTab.GetComponentInChildren<Text>(), 11);
            _mapPrompt = FitLine(Label(panel, "", choicesX, tabY, choicesW, tabHeight, 17, Accent), 12);
            _placeLayer = Group(panel, "City destinations");
            _rampLayer = Group(panel, "Stunt destinations");
            var shortNames = _portrait && _width < 450;
            var details = new[] { "Downtown", "Waterfront", "Coastal escape", "Green spaces", "Industrial lanes", "Driving circuit" };
            for (int i = 0; i < _destinations.Length; i++)
            {
                int index = i;
                var pin = _placePins[i] = Label(_placeLayer.transform, (i + 1).ToString(), 0, 0, 24, 24, 16, Ink, TextAnchor.MiddleCenter);
                pin.rectTransform.pivot = new Vector2(.5f, .5f);
                pin.font = _displayFont;
                pin.fontSize = 16;
                var button = _destinations[i] = ActionButton(_placeLayer.transform, "Explore destination " + i, "",
                    choicesX + i % 2 * (half + gap), choicesY + i / 2 * (choiceHeight + gap), half, choiceHeight,
                    () => _session.ExploreDestination(index), TileColor, White);
                var name = TitleCase(CityRoadNetwork.Places[i].name);
                if (shortNames && i == 1) name = "Marina";
                if (shortNames && i == 5) name = "Apex circuit";
                FitLine(Label(button.transform, (i + 1).ToString("00"), 12, compact ? 14 : 5, 30, 22, 13, Accent), 11);
                FitLine(Label(button.transform, name, compact ? 41 : 12, compact ? 13 : 31,
                    half - (compact ? 75 : 24), 25, PixelFont(16, 16), White), 11);
                if (!_portrait && !compact) Label(button.transform, details[i], 12, 62, half - 24, 20, 13, Muted);
                var check = Shape(button.transform, "Visited " + i, half - 30, compact ? 16 : 7, 19, 19, RacingHudGraphic.Shape.Icon, Accent);
                check.symbol = RacingHudGraphic.Symbol.Check;
                _visitedChecks[i] = check.gameObject;
            }
            for (int i = 0; i < _rampCards.Length; ++i)
            {
                int index = i;
                var spec = StuntRamps.Specs[i];
                var button = _rampCards[i] = ActionButton(_rampLayer.transform, "Explore ramp " + i, "",
                    choicesX, choicesY + i * (choiceHeight + gap), choicesW, choiceHeight,
                    () => _session.ExploreRamp(index), TileColor, White);
                var chevrons = Shape(button.transform, "Approach " + i, 14, (choiceHeight - 25) * .5f,
                    25, 25, RacingHudGraphic.Shape.Icon, Accent);
                chevrons.symbol = RacingHudGraphic.Symbol.Ramp;
                chevrons.rectTransform.pivot = new Vector2(.5f, .5f);
                chevrons.rectTransform.anchoredPosition = new Vector2(26, -choiceHeight * .5f);
                chevrons.rectTransform.localRotation = Quaternion.Euler(0, 0, -spec.yaw);
                FitLine(Label(button.transform, spec.name, 51, choiceHeight * .5f - 23, choicesW - 80, 24, 17, White), 12);
                _rampTips[i] = FitLine(Label(button.transform, "", 51, choiceHeight * .5f + 1, choicesW - 80, 22, 14, Muted), 11);
                Glyph(button.transform, RacingHudGraphic.Symbol.ArrowRight, choicesW - 28, choiceHeight * .5f - 8, 16, Muted);
            }
            _mapAdvice = !_portrait && !compact ? FitLine(Label(panel, "", choicesX, choicesY + 303, choicesW, 48, 14, Muted), 12) : null;
            _mapAction = ActionButton(panel, "Clear navigation route", "Clear route", 24, bottom, (w - 58) * .5f, 48,
                _session.ResetMapRoute, TileColor, White, 15).GetComponentInChildren<Text>();
            FitLine(_mapAction, 12);
            var resume = IconAction(panel, "Close city map", "Keep driving", RacingHudGraphic.Symbol.ArrowRight,
                34 + (w - 58) * .5f, bottom, (w - 58) * .5f, 48, _session.CloseMap, true);
            FitLine(resume.GetComponentInChildren<Text>(), 12);
        }

        private void ShowMapLayer(bool ramps)
        {
            bool pinned = _session.VisitMission;
            var nav = _session.Navigation;
            _showRamps = _worldMap.showRamps = ramps && !pinned;
            _worldMap.SetVerticesDirty();
            _placeLayer.SetActive(!_showRamps);
            _rampLayer.SetActive(_showRamps);
            _placesTab.gameObject.SetActive(!pinned);
            _rampsTab.gameObject.SetActive(!pinned);
            _mapPrompt.gameObject.SetActive(pinned);
            if (pinned) SetText(_mapPrompt, "Mission route  /  " + TitleCase(CityRoadNetwork.Places[_session.Goal.Route].name));
            else
            {
                TintGarageTab(_placesTab, !_showRamps, Accent);
                TintGarageTab(_rampsTab, _showRamps, Accent);
            }
            SetText(_mapStatus, _showRamps ? "Choose a ramp for approach directions" :
                $"{nav.VisitedCount} of {_destinations.Length} places explored");
            SetText(_mapAction, pinned ? "Recalculate" : "Clear route");
            if (_mapAdvice != null) SetText(_mapAdvice, pinned ? "Finish this visit to explore other destinations."
                : _showRamps ? "Follow the chevrons. Tap Trick as the car takes off."
                : "Choose a place for directions. Check marks show past visits.");

            void Highlight(Button button, bool selected)
            {
                var card = (RacingHudGraphic)button.targetGraphic;
                card.color = selected ? SelectedColor : TileColor;
                card.borderColor = selected ? CoastalHudTheme.Amber : BorderColor;
                card.strokeWidth = selected ? 2 : 1;
                card.SetVerticesDirty();
            }

            if (_showRamps)
            {
                var speed = _session.InCareer && _session.Goal.Goal == CoastGoal.Launch ? _session.Goal.JumpSpeed : 35;
                for (int i = 0; i < _rampCards.Length; i++)
                {
                    var direction = StuntRamps.Specs[i].yaw == 0 ? "Northbound" : "Southbound";
                    SetText(_rampTips[i], $"{direction}   /   {speed}+ km/h");
                    Highlight(_rampCards[i], nav.RampDestination == i);
                }
                return;
            }

            var rect = _worldMap.rectTransform;
            var scale = Mathf.Min((rect.sizeDelta.x - 8) / (CityRoadNetwork.MaxX - CityRoadNetwork.MinX),
                (rect.sizeDelta.y - 8) / (CityRoadNetwork.MaxZ - CityRoadNetwork.MinZ));
            var center = rect.anchoredPosition + rect.rect.center;
            Vector2 Project(Vector3 world) => center + new Vector2(world.x,
                world.z - (CityRoadNetwork.MinZ + CityRoadNetwork.MaxZ) * .5f) * scale;
            var player = Project(_session.vehicle.transform.position);
            for (int i = 0; i < _destinations.Length; i++)
            {
                var marker = Project(CityRoadNetwork.Places[i].position);
                _placePins[i].rectTransform.anchoredPosition = marker + RacingHudGraphic.PlacePinOffset(marker - player);
                _visitedChecks[i].SetActive((nav.VisitedMask & (1 << i)) != 0);
                _destinations[i].interactable = !pinned || i == _session.Goal.Route;
                Highlight(_destinations[i], nav.Destination == i);
            }
        }

        public void RefreshPhase()
        {
            var phase = _session.Phase;
            // The simulation is frozen until Go. Preserve a pre-held pedal only
            // across this transition, and clear all controls for pauses or menus.
            if (phase != CarCrashHudInput.RunPhase.Driving || !_countdown.activeSelf) ReleaseControls();
            if (SettingsVisible && phase is not (CarCrashHudInput.RunPhase.Home or CarCrashHudInput.RunPhase.Paused)) ShowSettings(false);
            var menu = phase is CarCrashHudInput.RunPhase.Home or CarCrashHudInput.RunPhase.Briefing or CarCrashHudInput.RunPhase.Showroom;
            _atmosphere.showroom = menu;
            _home.SetActive(phase == CarCrashHudInput.RunPhase.Home);
            if (_home.activeSelf) RefreshHome();
            _briefing.SetActive(phase == CarCrashHudInput.RunPhase.Briefing);
            if (_briefing.activeSelf) RefreshBriefing();
            _showroom.SetActive(phase == CarCrashHudInput.RunPhase.Showroom);
            if (_showroom.activeSelf)
            {
                SetText(_garageBack, _session.GarageForMission ? (_session.IsTrial ? "Race" : "Mission") : "Home");
                RefreshVehicle();
            }
            _race.SetActive(phase is CarCrashHudInput.RunPhase.Driving or CarCrashHudInput.RunPhase.Countdown);
            _controls.SetActive(_race.activeSelf);
            _countdown.SetActive(phase == CarCrashHudInput.RunPhase.Countdown);
            _pause.SetActive(phase == CarCrashHudInput.RunPhase.Paused&&!_session.MapVisible);
            if (!_pause.activeSelf) CloseGaragePrompt();
            if (_pause.activeSelf)
            {
                _garageButton.interactable = !_session.IsDuel;
                SetText(_repairLabel, _session.scoring.PowerLimited ? "Repair & reset" : "Unstuck");
                SetText(_pauseHeadline, _session.IsDuel ? "Race in progress" : _session.TrackingDaily ? _session.TrackedGoal.Title : _session.InCareer ? _session.Goal.Title : "Take a moment.");
                SetText(_pauseNote, _session.IsDuel ? "The Wi-Fi race clock keeps running." : _session.TrackingDaily
                    ? DailyInstruction() : _session.IsTrial ? "Recovery adds 4 seconds to your time." :
                    _session.scoring.PowerLimited ? "Repair & reset restores engine power." :
                    _session.InCareer ? _session.Goal.Objective : "Resume whenever you’re ready.");
            }
            _map.SetActive(_session.MapVisible && !_session.IsMission);
            if (_map.activeSelf)
            {
                if (!_cityMapOpen)
                    _showRamps = _session.Navigation.RampDestination >= 0 ||
                        (_session.Navigation.Destination < 0 && _session.InCareer && _session.Goal.Goal is CoastGoal.Launch or CoastGoal.Trick);
                ShowMapLayer(_showRamps);
            }
            _cityMapOpen = _map.activeSelf;
            _missionMap.SetActive(_session.MapVisible && _session.IsMission);
            var result = phase == CarCrashHudInput.RunPhase.Results;
            _careerReport.SetActive(result && _session.InCareer);
            if (_careerReport.activeSelf) ShowCareerReport();
            _results.SetActive(result && !_session.InCareer && !_session.IsMission);
            _missionResults.SetActive(result && !_session.InCareer && _session.IsMission && !_session.IsTrial && !_session.DrivingDemoActive);
            _timeTrialResults.SetActive(result && !_session.InCareer && _session.IsTrial);
            if (_missionResults.activeSelf) RefreshMissionResults();
            if (_timeTrialResults.activeSelf) RefreshTrialResults();
            if (_results.activeSelf)
            {
                ResultText("Result status", (_session.NewBest ? "New best" : "Complete")+"   /   "+_session.Earnings);
                ResultText("Run highlights",$"Tricks {_session.Coast.Tricks}   /   Escapes {_session.Competition.Escapes} (+{_session.Competition.EscapeCredits:N0} credits)   /   Busts {_session.Competition.Busts}");
                ResultText("Final score", _session.scoring.Score.ToString("N0"));
                ResultText("Final hits", _session.scoring.Hits.ToString("00"));
                ResultText("Final chain", _session.scoring.Streak.Longest.ToString());
                ResultText("Streak bonus", _session.TrackingDaily ? DailyInstruction(true) : _session.scoring.Streak.BonusPoints > 0
                    ? $"Includes {_session.scoring.Streak.BonusPoints:N0} streak points" : "Hit again within 5 seconds for a bonus");
                ResultText("Final speed", _session.PeakSpeed.ToString("0"));
            }
            RefreshDrivingDemoHud();
        }

        private void ResultText(string name, string value)
        {
            foreach (var text in _results.GetComponentsInChildren<Text>(true))
                if (text.name == name) text.text = value;
        }

        public void RefreshPaint()
        {
            _paintLabel.text = TitleCase(CarCrashHudInput.PaintNames[_session.PaintIndex]);
            for (var i = 0; i < _swatches.Length; i++)
            {
                var graphic=(RacingHudGraphic)_swatches[i];
                graphic.borderColor=i==_session.PaintIndex ? White : new Color(1,1,1,.16f);
                graphic.strokeWidth=i==_session.PaintIndex ? 3 : 1;
                graphic.GetComponent<Button>().interactable = CarCrashHudInput.PaintUnlocked(i);
                graphic.SetVerticesDirty();
            }
            var goldLocked = !CarCrashHudInput.PaintUnlocked(_swatches.Length - 1);
            _goldLock.SetActive(goldLocked);
            _goldHint.SetActive(goldLocked);
        }

        public void RefreshVehicle()
        {
            RefreshGarageCatalog();
        }

        public void RefreshTelemetry()
        {
            var car = _session.vehicle;
            var score = _session.scoring;
            var course = _session.IsMission ? _session.Mission : null;
            var total = course != null ? course.Score : score.Score;
            var hits = course != null ? course.Hits : score.Hits;
            if (_missionResults.activeSelf)
            {
                var gamesMessage = _session.PlayGames.Message;
                SetText(_missionStatus, string.IsNullOrEmpty(gamesMessage) ? _missionResultStatus : gamesMessage);
            }
            var dt = Time.unscaledDeltaTime;
            _displaySpeed = Mathf.Lerp(_displaySpeed, car.SpeedKmh, 1f - Mathf.Exp(-10f * dt));
            SetText(_score, _session.IsTrial ? $"{course.PassedCheckpoints}/{course.CheckpointCount}" :
                _session.InCareer && _session.Goal.DriveTarget > 0 ? CareerDistance(_session.Goal) :
                total.ToString("N0"));
            var streak = score.Streak;
            var active = course == null && streak.Count(Time.time) > 0;
            _streakFill.parent.gameObject.SetActive(active);
            if (active) SetFill(_streakFill, streak.Remaining(Time.time));
            RefreshDriveCard(course, active ? $"Combo {streak.Multiplier(Time.time):0.##}x" : "Score", active);
            SetText(_speed, Mathf.RoundToInt(_displaySpeed).ToString("0"));
            SetText(_gear, car.Reversing ? "R" : car.SpeedKmh < 1f ? "N" : Mathf.Clamp(Mathf.FloorToInt(car.SpeedKmh / 38f) + 1, 1, 6).ToString());
            var airborne = _session.Coast.Airborne;
            var trickTime = _session.Coast.TrickRemaining;
            _boostButton.gameObject.SetActive(_session.Phase == CarCrashHudInput.RunPhase.Driving && (!airborne || trickTime > 0f));
            SetText(_boostLabel, airborne ? "Trick" : car.BoostActive ? "Active" : "Nitro");
            SetFill(_boostFill, airborne ? trickTime : car.BoostCharge);
            SetFill(_damageFill, 1f - score.Damage / 100f);
            _damageFill.GetComponent<Image>().color = score.Damage > 65f ? new Color(1f, 0.43f, 0.35f) : Accent;
            _dial.value = Mathf.Clamp01(_displaySpeed / Mathf.Max(1f, car.maxSpeedKmh));
            _dial.boosting = car.BoostActive;
            if (_race.activeSelf) _dial.SetVerticesDirty();
            if (_race.activeSelf) _radar.SetVerticesDirty();
            _atmosphere.value = car.SpeedKmh / 240f;
            _atmosphere.boosting = car.BoostActive;
            _atmosphere.SetVerticesDirty();
            _boostButton.color = car.BoostActive || airborne ? new Color(.52f,.24f,.13f,.98f) : InstrumentGlass;
            _gear.color = car.Reversing ? CoastalHudTheme.Amber : Accent;
            RefreshLiveProgress(course, hits);
            if (_missionMap.activeSelf) _missionRoute.SetVerticesDirty();
            var sinceImpact = course != null ? Time.unscaledTime - course.LastHitTime : Time.realtimeSinceStartup - score.LastImpactRealtime;
            var feedbackDuration = course != null ? 1.35f : 2.2f;
            _impact.alpha = _session.Phase == CarCrashHudInput.RunPhase.Driving && sinceImpact < feedbackDuration
                ? Mathf.Clamp01((feedbackDuration - sinceImpact) * 2.8f) : 0f;
            if (_impact.alpha > 0)
            {
                SetText(_impactTitle, course != null ? course.LastTarget : score.LastImpactLabel);
                var policeHit = course == null && score.LastImpactScore == 0 && score.LastImpactLabel is "Police ram" or "Police fire";
                _impactScore.color = policeHit ? new Color32(255, 126, 105, 255) : CoastalHudTheme.Amber;
                SetText(_impactScore, policeHit ? $"Body {100f - score.Damage:0}%" :
                    $"+{(course != null ? course.LastPoints : score.LastImpactScore):N0}");
                var enter = Mathf.Clamp01(sinceImpact / .18f);
                ((RectTransform)_impact.transform).anchoredPosition = new Vector2(8f * (1f - enter) * (1f - enter), (1f - _impact.alpha) * 5f);
                _impactScore.transform.localScale = Vector3.one * (1f + (1f - enter) * .13f);
            }
            if (_countdown.activeSelf)
            {
                SetText(_countdownText, Mathf.Max(1, Mathf.CeilToInt(_session.CountdownRemaining)).ToString());
                var fraction = Mathf.Repeat(_session.CountdownRemaining, 1f);
                _countdownText.transform.parent.localScale = Vector3.one * (1f + fraction * 0.07f);
            }
        }

        public void ReleaseControls()
        {
            _left?.Release(); _right?.Release(); _gas?.Release(); _brake?.Release(); _reverse?.Release();
        }

        private void PlaceLogo(Transform root, string name, float x, float y, float width)
        {
            var height = width / LogoAspect;
            if (_coastalLogo == null)
            {
                Label(root, "Crash Car · Elysian", x, y, width, height, width > 200 ? 34 : 16, White);
                return;
            }
            var logo = Rect(root, name, x, y, width, height).gameObject.AddComponent<RawImage>();
            logo.texture = _coastalLogo;
            logo.uvRect = LogoRegion;
            logo.color = Color.white;
            logo.raycastTarget = false;
        }

        private void Chip(Transform parent,string label,float x,float y,float width,Color background,Color foreground)
        {
            var panel=Shape(parent,label+" badge",x,y,width,30,RacingHudGraphic.Shape.Panel,background);
            panel.cornerRadius=15;panel.strokeWidth=0;
            Label(panel.transform,label,8,0,width-16,30,12,foreground,TextAnchor.MiddleCenter).font=_mediumFont;
        }

        private void Glyph(Transform parent,RacingHudGraphic.Symbol symbol,float x,float y,float size,Color tint)
        {
            var icon=Shape(parent,symbol+" icon",x,y,size,size,RacingHudGraphic.Shape.Icon,tint);
            icon.symbol=symbol;
        }

        private Button IconAction(Transform parent,string name,string label,RacingHudGraphic.Symbol symbol,float x,float y,float width,float height,UnityAction action,bool primary=false)
        {
            height=Mathf.Max(height,MinimumButtonHeight);
            var foreground=primary ? Ink : White;
            var button=ActionButton(parent,name,label,x,y,width,height,action,primary ? Primary : TileColor,foreground,height>=80 ? 22 : 16);
            var text=button.GetComponentInChildren<Text>();
            var iconOnly=string.IsNullOrEmpty(label);var showIcon=iconOnly||width>=text.preferredWidth+50;
            if(showIcon)
            {
                var size=Mathf.Min(iconOnly ? Mathf.Clamp(height*.43f,20,26) : 18, Mathf.Min(width, height) * .64f);
                const float inset=12;
                Glyph(button.transform,symbol,iconOnly ? (width-size)*.5f : inset,(height-size)*.5f,size,foreground);
                if(!iconOnly)
                {
                    var rect=text.rectTransform;
                    rect.anchoredPosition=new Vector2(inset+size+8,0);
                    rect.sizeDelta=new Vector2(width-rect.anchoredPosition.x-inset,height);
                    text.alignment=TextAnchor.MiddleLeft;
                }
            }
            return button;
        }

        private static string TitleCase(string value)=>System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value.ToLowerInvariant()).Replace(" Gt"," GT").Replace(" Awd"," AWD").Replace(" Suv"," SUV");

        private float Units(float pixels) => pixels*_scaler.referenceResolution.y/Mathf.Max(1,Screen.height);
        // Short desktop windows can use the tall layout. Keep its 44-unit
        // button rows intact instead of expanding them into the following row.
        private float MinimumButtonHeight => Application.isMobilePlatform ? Units(40) : Mathf.Min(44f, Units(40));
        private int PixelFont(int size,float minimumPixels) => Mathf.Max(size,Mathf.CeilToInt(Units(minimumPixels)));

        private Text Label(Transform parent, string value, float x, float y, float width, float height, int size,
            Color tint, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            size = PixelFont(size,12f);
            var rect = Rect(parent, value, x, y, width, Mathf.Max(height,size*1.2f));
            var text = rect.gameObject.AddComponent<Text>();
            text.font = size >= 24 ? _displayFont : _font;
            text.fontSize = size;
            text.fontStyle = FontStyle.Normal;
            text.color = tint;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        private RacingHudGraphic Shape(Transform parent, string name, float x, float y, float width, float height,
            RacingHudGraphic.Shape shape, Color tint)
        {
            var node = Rect(parent, name, x, y, width, height).gameObject;
            node.AddComponent<CanvasRenderer>();
            var graphic = node.AddComponent<RacingHudGraphic>();
            graphic.shape = shape;
            graphic.color = tint;
            graphic.accent = Accent;
            graphic.borderColor = BorderColor;
            graphic.raycastTarget = false;
            return graphic;
        }

        private Button ActionButton(Transform parent, string name, string label, float x, float y, float width, float height,
            UnityAction action, Color background, Color foreground, int fontSize = 16)
        {
            fontSize = PixelFont(fontSize,16f);
            height = Mathf.Max(height,MinimumButtonHeight);
            var graphic = Shape(parent, name, x, y, width, height, RacingHudGraphic.Shape.Panel, background);
            graphic.raycastTarget = true;
            var button = graphic.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            graphic.cornerRadius=14;
            var colors = button.colors;
            colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f);
            colors.pressedColor = new Color(.78f,.84f,.79f);
            colors.fadeDuration = .12f;
            button.colors = colors;
            button.gameObject.AddComponent<HudButtonMotion>();
            button.onClick.AddListener(action);
            var text=Label(graphic.transform, label, 7, 0, width - 14, height, fontSize, foreground, TextAnchor.MiddleCenter);
            text.horizontalOverflow=HorizontalWrapMode.Overflow;
            text.font=_mediumFont;
            return button;
        }

        private HudHoldButton HoldButton(Transform parent, string name, string label, float x, float y, float width, float height,
            Color background, int size = 28)
        {
            size = PixelFont(size,14f);
            var graphic = Shape(parent, name, x, y, width, height, RacingHudGraphic.Shape.Panel, background);
            graphic.raycastTarget = true;
            var hold = graphic.gameObject.AddComponent<HudHoldButton>();
            Label(graphic.transform, label, 2, 0, width - 4, height, size, White, TextAnchor.MiddleCenter).font=_mediumFont;
            return hold;
        }

        private RectTransform Meter(Transform parent, string name, float x, float y, float width, float height, Color tint)
        {
            var track = Solid(parent, name, x, y, width, height, new Color(0.75f, 0.92f, 0.83f, 0.22f));
            var fill = Solid(track, "Fill", 0, 0, width, height, tint);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            return fill;
        }

        private static void SetFill(RectTransform rect, float amount) => rect.anchorMax = new Vector2(Mathf.Clamp01(amount), 1f);
        private static void SetText(Text text, string value) { if (text.text != value) text.text = value; }
        private void Rule(Transform parent, float x, float y, float width) => Solid(parent, "Divider", x, y, width, 1, BorderColor);
        private RectTransform Solid(Transform parent, string name, float x, float y, float width, float height, Color tint)
        {
            var rect = Rect(parent, name, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = tint;
            image.raycastTarget = false;
            return rect;
        }
        private void Dim(Transform parent)
        {
            Solid(parent, "Modal backdrop", 0, 0, _width, _height, new Color(.008f, .031f, .032f, .70f)).GetComponent<Image>().raycastTarget = true;
        }
        private static GameObject Group(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            if(name is "Home screen" or "Live garage" or "Pause menu" or "Run results" or "Explore city map" or "Driving guide")rect.gameObject.AddComponent<HudPanelMotion>();
            return rect.gameObject;
        }
        private static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }
        private void OnDestroy()
        {
            if (_canvas != null) Destroy(_canvas.gameObject);
        }
    }
}

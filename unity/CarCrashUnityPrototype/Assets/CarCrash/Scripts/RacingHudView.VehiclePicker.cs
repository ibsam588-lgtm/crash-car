using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView
    {
        private const float GarageDeckHeight = 380f;
        private float GarageCardWidth;
        private float GarageCardStep => GarageCardWidth + 8f;
        private static readonly Color GarageDeck = new Color32(10, 19, 33, 251);
        private static readonly Color GarageTile = new Color32(30, 46, 66, 255);
        private static readonly Color GarageSlate = new Color32(17, 28, 46, 255);
        private static readonly Color PremiumAccent = CoastalHudTheme.Amber;
        // Retain a raycast surface even on renderers that cull fully transparent meshes.
        private static readonly Color ToolSurface = new Color32(255, 255, 255, 2);

        private sealed class VehicleTile
        {
            public int Index;
            public RacingHudGraphic Surface;
            public Text Name, Status;
            public GameObject Lock;
        }

        private sealed class VehicleShelf
        {
            public ScrollRect Scroll;
            public readonly List<VehicleTile> Tiles = new();
        }

        private readonly VehicleShelf[] _garageShelves = new VehicleShelf[2];
        private readonly int[] _lastShelfRide = { -1, -1 };
        private readonly Text[] _garageStatAmounts = new Text[4];
        private readonly GarageStatMeter[] _garageMeters = new GarageStatMeter[4];
        private Text _garageClass, _garageStatus, _comparisonLabel, _garageBalance, _tuneAction;
        private GarageVehicle _compareAgainst;
        private Button _customizeRide;
        private Button _fleetTab, _premiumTab, _paintTab;
        private GameObject _garagePalette;
        private int _shownShelf = -1;
        private float _nextRentalRefresh;

        private void BuildGarageCatalog(Transform root)
        {
            var pad = _portrait ? 12f : _compactWide ? 16f : 24f;
            var deckWidth = _portrait ? _width - 2f * pad : Mathf.Min(392f, _width * .49f - 12f);
            var deckTop = _portrait ? _height - GarageDeckHeight - 10f : (_height - GarageDeckHeight) * .5f;
            var headerX = _portrait ? pad + 5f : deckWidth + pad * 2f;
            var logoWidth = _portrait ? 106f : _compactWide ? 104f : 123f;
            PlaceLogo(root, "Coastal Circuit garage logo", headerX, 14f, logoWidth);
            var backWidth = _portrait ? 104f : 94f;
            _garageBack = IconAction(root, "Garage to home", "Home", RacingHudGraphic.Symbol.ArrowLeft,
                _width - pad - backWidth, 18f, backWidth, 42f, _session.ReturnFromGarage).GetComponentInChildren<Text>();
            var titleX = headerX + logoWidth + 10f;
            var availableTitleWidth = _width - pad - backWidth - titleX - 8f;
            var balanceWidth = Mathf.Min(155, availableTitleWidth);
            if (availableTitleWidth - balanceWidth > 130f)
                Label(root, "Garage", titleX, 22f, availableTitleWidth - balanceWidth, 36f, 29, White);
            _garageBalance = WalletChip(root, _width - pad - backWidth - balanceWidth - 8, 18, balanceWidth);

            var deck = Shape(root, "Garage collection panel", pad, deckTop, deckWidth, GarageDeckHeight,
                RacingHudGraphic.Shape.Panel, GarageDeck);
            deck.cornerRadius = 21f;
            deck.borderColor = new Color32(172, 199, 233, 76);
            deck.raycastTarget = true;

            const float inset = 15f;
            var contentWidth = deckWidth - 2f * inset;
            _vehicleName = FitLine(Label(deck.transform, "", inset, 10f, contentWidth - 95f, 36f, 29, Frost), 16);
            _garageStatus = FitLine(Label(deck.transform, "", deckWidth - inset - 95, 15f, 95, 25f, 14,
                PremiumAccent, TextAnchor.MiddleRight), 11);
            _garageClass = FitLine(Label(deck.transform, "", inset, 44f, contentWidth, 22f, 13, Mist), 11);
            _garageClass.font = _mediumFont;
            BuildGarageGauges(deck.transform, inset, 77f, contentWidth);
            Rule(deck.transform, inset, 143, contentWidth);

            var tabWidth = Mathf.Min(Mathf.Max(113f,Units(80)), contentWidth * .32f);
            _fleetTab = ActionButton(deck.transform, "Garage fleet tab", "Fleet", inset, 151f, tabWidth, 40f,
                () => SelectGarageShelf(0), Color.clear, White);
            _premiumTab = ActionButton(deck.transform, "Garage premium tab", "Premium", inset + tabWidth, 151f, tabWidth, 40f,
                () => SelectGarageShelf(1), Color.clear, White);
            var pinWidth = Mathf.Min(170f, contentWidth - tabWidth * 2f);
            var compare = ActionButton(deck.transform, "Compare car", "", deckWidth - inset - pinWidth, 151, pinWidth, 40,
                ToggleComparison, ToolSurface, White);
            ((RacingHudGraphic)compare.targetGraphic).strokeWidth = 0;
            _comparisonLabel = FitLine(Label(compare.transform, "", 5, 0, pinWidth - 10, 40, 14,
                Accent, TextAnchor.MiddleCenter), 11);
            BuildGarageShelves(deck.transform, inset, 198f, contentWidth);

            // Paint shares the shelf area. Keep the model visible while previewing shades.
            _garagePalette = Rect(deck.transform, "Paint palette", inset, 198, contentWidth, 67).gameObject;
            BuildGaragePaint(_garagePalette.transform, 0, 14f, contentWidth);
            _garagePalette.SetActive(false);
            var tools = Shape(deck.transform, "Vehicle tools", inset, 274, contentWidth, 42,
                RacingHudGraphic.Shape.Panel, GarageSlate);
            tools.strokeWidth = 0;
            var actionWidth = contentWidth / 4;
            _paintTab = ActionButton(tools.transform, "Paint colors", "Paint", 0, 0, actionWidth, 42,
                () => ShowGaragePalette(!_garagePalette.activeSelf), ToolSurface, Frost);
            _customizeRide = ActionButton(tools.transform, "Customize ride", "Style", actionWidth, 0, actionWidth, 42,
                () => OpenGaragePage(GaragePage.Style), ToolSurface, Frost);
            ActionButton(tools.transform, "Driver style", "Driver", 2 * actionWidth, 0, actionWidth, 42,
                () => OpenGaragePage(GaragePage.Driver), ToolSurface, Frost);
            _tuneAction = ActionButton(tools.transform, "Performance shop", "Tune", 3 * actionWidth, 0, actionWidth, 42,
                () => OpenGaragePage(GaragePage.Tune), ToolSurface, Accent).GetComponentInChildren<Text>();
            foreach (var tool in tools.GetComponentsInChildren<Button>(true))
                ((RacingHudGraphic)tool.targetGraphic).strokeWidth = 0;
            for (var i = 1; i < 4; i++) Solid(tools.transform, "Tool divider", actionWidth * i, 12, 1, 18, BorderColor);

            _garageDrive = ActionButton(deck.transform, "Start engine", "Drive", inset, 324f, contentWidth, 42f,
                _session.ConfirmGarage, Primary, Ink, 18).GetComponentInChildren<Text>();
        }

        private void ShowGaragePalette(bool visible)
        {
            _garagePalette.SetActive(visible);
            _garageShelves[0].Scroll.gameObject.SetActive(!visible && _shownShelf == 0);
            _garageShelves[1].Scroll.gameObject.SetActive(!visible && _shownShelf == 1);
            _paintTab.targetGraphic.color = visible ? SelectedColor : ToolSurface;
            SetText(_paintTab.GetComponentInChildren<Text>(true), visible ? "Done" : "Paint");
        }

        private void BuildGarageGauges(Transform root, float x, float y, float width)
        {
            const float gap = 12f;
            var cardWidth = (width - 3 * gap) / 4;
            var labels = new[] { "Speed", "Acceleration", "Steering", "Armor" };
            var captions = new[] { "km/h", "Accel. m/s²", "Steering", "Armor" };
            for (var i = 0; i < labels.Length; i++)
            {
                var card = Rect(root, labels[i] + " gauge", x + i * (cardWidth + gap), y, cardWidth, 58);
                _garageStatAmounts[i] = FitLine(Label(card, "", 0, 0, cardWidth, 25, 20, Frost), 14);
                FitLine(Label(card, captions[i], 0, 24, cardWidth, 20, 13, Mist), 10).font = _mediumFont;
                var meter = Rect(card, labels[i] + " meter", 0, 48, cardWidth, 5f);
                meter.gameObject.AddComponent<CanvasRenderer>();
                _garageMeters[i] = meter.gameObject.AddComponent<GarageStatMeter>();
                _garageMeters[i].color = Accent;
                _garageMeters[i].raycastTarget = false;
            }
        }

        private void BuildGarageShelves(Transform root, float x, float y, float width)
        {
            // Reveal a slice of the next thumbnail to signal horizontal scrolling.
            var columns = Mathf.Clamp(Mathf.FloorToInt((width + 8f) / 106f), 2, 7);
            GarageCardWidth = Mathf.Max(98, (width + 8f) / (columns + .22f) - 8f);
            var rides = _session.Garage?.vehicles;
            for (var shelfIndex = 0; shelfIndex < _garageShelves.Length; shelfIndex++)
            {
                var lane = Rect(root, shelfIndex == 0 ? "Fleet collection" : "Premium collection", x, y, width, 67f);
                var viewport = Rect(lane, "Vehicle shelf viewport", 0, 0, width, 67f);
                viewport.gameObject.AddComponent<RectMask2D>();
                var inputSurface = viewport.gameObject.AddComponent<Image>();
                inputSurface.color = Color.clear;
                var content = Rect(viewport, "Browse vehicles", 0, 0, width, 66f);
                var scroll = lane.gameObject.AddComponent<ScrollRect>();
                scroll.horizontal = true;
                scroll.vertical = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.viewport = viewport;
                scroll.content = content;
                var shelf = _garageShelves[shelfIndex] = new VehicleShelf { Scroll = scroll };
                if (rides == null) continue;
                for (var index = 0; index < rides.Length; index++)
                {
                    var ride = rides[index];
                    if (ride.premium != (shelfIndex == 1)) continue;
                    var slot = index;
                    var tile = ActionButton(content, "Select vehicle " + ride.id, "", GarageCardStep * shelf.Tiles.Count, 0,
                        GarageCardWidth, 66f, () => _session.SelectVehicle(slot), GarageTile, White);
                    var portrait = Rect(tile.transform, "Car portrait", (GarageCardWidth - 96f) / 2, 0, 96, 43).gameObject.AddComponent<RawImage>();
                    portrait.texture = Resources.Load<Texture2D>("FleetCards/" + ride.id);
                    portrait.raycastTarget = false;
                    portrait.enabled = portrait.texture != null;
                    var title = FitLine(Label(tile.transform, GarageTileName(ride), 5f, 42f, GarageCardWidth - 10f, 21f, 13,
                        White, TextAnchor.MiddleCenter), 10);
                    var status = Label(tile.transform, "", 3f, 0f, GarageCardWidth - 6f, 42f, 12, Muted, TextAnchor.MiddleCenter);
                    status.gameObject.SetActive(!portrait.enabled);
                    var item = new VehicleTile { Index = index, Surface = (RacingHudGraphic)tile.targetGraphic, Name = title, Status = status };
                    if (ride.premium)
                    {
                        var lockIcon = Shape(tile.transform, "Rental lock", GarageCardWidth - 20, 3, 16, 16,
                            RacingHudGraphic.Shape.Icon, PremiumAccent);
                        lockIcon.symbol = RacingHudGraphic.Symbol.Lock;
                        item.Lock = lockIcon.gameObject;
                        lockIcon.gameObject.SetActive(CarCrashHudInput.RideLocked(ride));
                    }
                    shelf.Tiles.Add(item);
                }
                content.sizeDelta = new Vector2(Mathf.Max(width, shelf.Tiles.Count * GarageCardStep - 8f), 66f);
            }
            _shownShelf = -1;
        }

        private void BuildGaragePaint(Transform root, float x, float y, float width)
        {
            var spacing = Mathf.Min(43f, (width - 108f) / _swatches.Length);
            var chipWidth = spacing - 5;
            var paintX = x + _swatches.Length * spacing + 4;
            _paintLabel = FitLine(Label(root, "", paintX, y - 2, x + width - paintX, 21f, 13, White), 10);
            for (var i = 0; i < _swatches.Length; i++)
            {
                var paint = i;
                var button = ActionButton(root, "Paint " + CarCrashHudInput.PaintNames[i], "",
                    x + i * spacing, y + (38f - chipWidth) / 2, chipWidth, chipWidth, () => _session.SelectPaint(paint), CarCrashHudInput.PaintColors[i], White);
                var graphic = (RacingHudGraphic)button.targetGraphic;
                graphic.rectTransform.sizeDelta = new Vector2(chipWidth, chipWidth);
                graphic.shape = RacingHudGraphic.Shape.Circle;
                _swatches[i] = graphic;
                if (i != _swatches.Length - 1) continue;
                var mark = Shape(button.transform, "Track Gold locked", (chipWidth - 13f) * .5f, (chipWidth - 13f) * .5f,
                    13f, 13f, RacingHudGraphic.Shape.Icon, White);
                mark.symbol = RacingHudGraphic.Symbol.Lock;
                _goldLock = mark.gameObject;
            }
            _goldHint = FitLine(Label(root, "Quick play\nImpact Run gold", paintX, y + 17f, x + width - paintX, 28, 12, Muted), 10).gameObject;
        }

        private void SelectGarageShelf(int index)
        {
            if (_garagePalette.activeSelf) ShowGaragePalette(false);
            if (_shownShelf == index) return;
            var shelf = _garageShelves[index];
            if (shelf.Tiles.Count == 0) return;
            var last = _lastShelfRide[index];
            _session.SelectVehicle(last >= 0 ? last : shelf.Tiles[0].Index);
        }

        private static void PositionGarageShelf(ScrollRect scroll, float offset)
        {
            var available = scroll.viewport.rect.width;
            scroll.StopMovement();
            scroll.content.anchoredPosition = new Vector2(-Mathf.Clamp(offset, 0f, scroll.content.rect.width - available), 0f);
        }

        private void ToggleComparison()
        {
            _compareAgainst = _compareAgainst == null ? _session.Garage?.Current : null;
            RefreshGarageCatalog();
        }

        private void RefreshGarageCatalog()
        {
            if (_garagePalette.activeSelf) ShowGaragePalette(false);
            var garage = _session.Garage;
            var ride = garage?.Current;
            var shelfIndex = ride?.premium == true ? 1 : 0;
            var shelf = _garageShelves[shelfIndex];
            var selected = garage?.SelectedIndex ?? -1;
            if (ride != null) _lastShelfRide[shelfIndex] = selected;

            SetText(_vehicleName, ride == null ? "Roadbreaker GT" : GarageName(ride.displayName));
            SetText(_garageClass, ride == null ? "" : FormatGarageClass(ride));
            SetText(_comparisonLabel, _compareAgainst == null ? "Compare" :
                "vs. " + GarageTileName(_compareAgainst) + "   ×");
            SetGarageGauge(0, ride == null ? "—" : $"{ride.topSpeed:0}", (ride?.topSpeed ?? 0f) / 320f, _compareAgainst?.topSpeed / 320f);
            SetGarageGauge(1, ride == null ? "—" : $"{ride.acceleration:0.0}", (ride?.acceleration ?? 0f) / 14f, _compareAgainst?.acceleration / 14f);
            SetGarageGauge(2, ride == null ? "—" : $"{ride.steering:0}°", (ride?.steering ?? 0f) / 46f, _compareAgainst?.steering / 46f);
            SetGarageGauge(3, ride == null ? "—" : $"{ride.DamageReduction:P0}", ride?.DamageReduction ?? 0f, _compareAgainst?.DamageReduction);
            RefreshGarageRentalStatus();

            if (_shownShelf != shelfIndex)
            {
                _shownShelf = shelfIndex;
                _garageShelves[0].Scroll.gameObject.SetActive(shelfIndex == 0);
                _garageShelves[1].Scroll.gameObject.SetActive(shelfIndex == 1);
                SetShelfTab(_fleetTab, shelfIndex == 0, Accent);
                SetShelfTab(_premiumTab, shelfIndex == 1, PremiumAccent);
            }

            for (var i = 0; i < shelf.Tiles.Count; i++)
            {
                var tile = shelf.Tiles[i];
                var spec = garage.vehicles[tile.Index];
                var active = tile.Index == selected;
                var accent = spec.premium ? PremiumAccent : CoastalHudTheme.Seafoam;
                var locked = CarCrashHudInput.RideLocked(spec);
                tile.Surface.color = active ? spec.premium ? new Color32(70, 52, 34, 255) : SelectedColor : GarageSlate;
                tile.Surface.borderColor = active ? accent : Color.clear;
                tile.Surface.strokeWidth = active ? 1.5f : 0f;
                tile.Surface.SetVerticesDirty();
                tile.Name.color = active ? accent : White;
                SetText(tile.Status, spec.premium ? locked ? "Locked" : "Ready" : spec.allWheelDrive ? "AWD" : "RWD");
                tile.Status.color = locked && active ? PremiumAccent : Muted;
                if (!active) continue;
                var scroll = shelf.Scroll;
                var left = Mathf.Max(0f, -scroll.content.anchoredPosition.x);
                var cardLeft = i * GarageCardStep;
                var cardRight = cardLeft + GarageCardWidth;
                var view = scroll.viewport.rect.width;
                if (cardLeft < left) PositionGarageShelf(scroll, cardLeft);
                else if (cardRight > left + view) PositionGarageShelf(scroll, cardRight - view);
            }
        }

        private void RefreshGarageRentalStatus()
        {
            var ride = _session.Garage?.Current;
            var premium = ride?.premium == true;
            var time = CarCrashHudInput.RentalRemaining(ride);
            var owned = GarageEconomy.Owns(ride);
            var locked = CarCrashHudInput.RideLocked(ride);
            var status = owned ? (premium ? "Owned" : "") : locked ? CarCrashHudInput.Credits(GarageEconomy.Price(ride)) : time.TotalHours >= 1
                ? $"{time.Hours + time.Days * 24}h {time.Minutes:00}m left" : $"{Mathf.Max(1, Mathf.CeilToInt((float)time.TotalMinutes))}m left";
            SetText(_garageStatus, ride == null ? "" : status);
            _garageStatus.color = owned ? Accent : PremiumAccent;
            SetText(_garageBalance, CoastWallet.Balance.ToString("N0"));
            SetText(_tuneAction, owned ? "Tune" : "Buy");
            _tuneAction.color = owned ? Accent : PremiumAccent;
            if (_garageShelves[1] != null)
                foreach (var tile in _garageShelves[1].Tiles)
                    tile.Lock.SetActive(CarCrashHudInput.RideLocked(_session.Garage.vehicles[tile.Index]));
            SetText(_garageDrive, locked ? "Watch clip   ·   24h pass" : _session.GarageRestart ? "Restart with this car" : _session.GarageForMission ? "Use car" : "Drive");
            _garageDrive.GetComponentInParent<RacingHudGraphic>(true).color = premium ? PremiumAccent : Energy;
            _customizeRide.interactable = ride != null && !locked;
            _customizeRide.GetComponentInChildren<Text>(true).color = locked ? new Color32(124, 141, 163, 255) : Frost;
        }

        private void TickGarageRental()
        {
            if (_session.Phase != CarCrashHudInput.RunPhase.Showroom || _session.Garage?.Current?.premium != true ||
                Time.unscaledTime < _nextRentalRefresh) return;
            _nextRentalRefresh = Time.unscaledTime + 1f;
            RefreshGarageRentalStatus();
        }

        private void SetGarageGauge(int index, string amount, float progress, float? pinned)
        {
            SetText(_garageStatAmounts[index], amount);
            _garageMeters[index].SetValue(progress, pinned);
        }

        private static void SetShelfTab(Button button, bool active, Color tint)
        {
            var graphic = (RacingHudGraphic)button.targetGraphic;
            graphic.strokeWidth = 0;
            graphic.color = active ? GarageTile : ToolSurface;
            graphic.SetVerticesDirty();
            button.GetComponentInChildren<Text>(true).color = active ? tint : Mist;
        }

        private static void TintGarageTab(Button button, bool active, Color tint)
        {
            var graphic = (RacingHudGraphic)button.targetGraphic;
            graphic.color = active ? tint : GarageSlate;
            graphic.borderColor = active ? tint : BorderColor;
            graphic.SetVerticesDirty();
            button.GetComponentInChildren<Text>(true).color = active ? Ink : White;
        }

        private static string GarageName(string name) => TitleCase(name).Replace(" Rs", " RS").Replace(" Xr", " XR");

        private string FormatGarageClass(GarageVehicle ride)
        {
            var chassis = $"{(ride.allWheelDrive ? "AWD" : "RWD")}  ·  {ride.mass:N0} kg";
            return _compactWide ? chassis : GarageName(ride.category) + "  ·  " + chassis;
        }

        private static string GarageTileName(GarageVehicle ride) => !string.IsNullOrEmpty(ride.shortName) ? ride.shortName : ride.id switch
        {
            "roadbreaker" => "Roadbreaker",
            "apex" => "Apex GT",
            "summit" => "Summit",
            "ridgeback" => "Ridgeback",
            "atlas" => "Atlas",
            "ironclaw" => "Ironclaw",
            "police" => "Interceptor",
            _ => GarageName(ride.displayName)
        };
    }
}

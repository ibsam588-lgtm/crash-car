using UnityEngine;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView
    {
        private enum GaragePage { Style, Tune, Driver }

        private GaragePage _garagePage;
        private GameObject _workshopView, _driverView, _tuningView, _purchaseView;
        private Text _workshopHeading, _workshopBalance, _workshopVehicle, _spendHint, _purchaseName;
        private Button _spendButton;
        private Text _spendLabel;
        private GaragePart _selectedPart;
        private readonly Button[] _partChoices = new Button[3];
        private readonly Text[] _partStats = new Text[3], _partCosts = new Text[3];
        private readonly RacingHudGraphic[,] _partLevels = new RacingHudGraphic[3, GarageEconomy.MaxLevel];
        private readonly Button[] _drivers = new Button[VehicleCabinOccupant.Characters.Length];
        private readonly RacingHudGraphic[] _outfits = new RacingHudGraphic[VehicleCabinOccupant.Outfits.Length];
        private Text _outfitLabel;
        private Button _helmetToggle;
        private GarageDriverPortrait _portraitStudio;
        private RawImage _purchasePortrait;

        private void OpenGaragePage(GaragePage page)
        {
            _garagePage = page;
            _selectedPart = GaragePart.Engine;
            ShowCustomization(true);
        }

        private Text WalletChip(Transform root, float x, float y, float width)
        {
            var chip = Shape(root, "Coin balance", x, y, width, 42f, RacingHudGraphic.Shape.Panel, GarageSlate);
            chip.cornerRadius = 21f;
            var left = 6f;
            if (width >= 100f)
            {
                var coin = Shape(chip.transform, "Coin", 10, 10, 22, 22, RacingHudGraphic.Shape.Circle, PremiumAccent);
                coin.borderColor = new Color32(185, 127, 55, 255);
                coin.strokeWidth = 2f;
                Glyph(coin.transform, RacingHudGraphic.Symbol.Bolt, 6, 5, 11, Ink);
                left = 35f;
            }
            var textWidth = width - left - 6f;
            FitLine(Label(chip.transform, "Credits", left, 21, textWidth, 18, 12, Mist, TextAnchor.MiddleCenter), 10);
            return FitLine(Label(chip.transform, "", left, 2, textWidth, 21, 16,
                PremiumAccent, TextAnchor.MiddleCenter), 10);
        }

        private void BuildGarageWorkshop(Transform showroom, float x, float width)
        {
            const float height = 410f, inset = 15f;
            var contentWidth = width - inset * 2;
            var y = _portrait ? _height - height - 12 : (_height - height) * .5f;
            var panel = Shape(showroom, "Garage workshop", x, y, width, height, RacingHudGraphic.Shape.Panel, GarageDeck);
            panel.cornerRadius = 21;
            panel.raycastTarget = true;
            _workshopView = panel.gameObject;
            var root = panel.transform;
            _workshopHeading = FitLine(Label(root, "", inset, 12, contentWidth - 120, 34, 26, White), 16);
            _workshopBalance = WalletChip(root, width - inset - 113, 15, 113);
            _helmetToggle = ActionButton(root, "Toggle driver helmet", "Helmet on", width - inset - 172,
                14, 172, 44, () =>
                {
                    VehicleCabinOccupant.ToggleHelmet();
                    SetDriverStyle(VehicleCabinOccupant.Outfit, VehicleCabinOccupant.Character);
                }, GarageTile, White);
            _workshopVehicle = FitLine(Label(root, "", inset, 46, contentWidth - 120, 22, 14, Muted), 11);
            Rule(root, inset, 74, contentWidth);
            _tuningView = Rect(root, "Performance upgrades", inset, 86, contentWidth, 225).gameObject;
            _purchaseView = Rect(root, "Permanent purchase", inset, 86, contentWidth, 225).gameObject;
            _driverView = Rect(root, "Driver profile", inset, 86, contentWidth, 225).gameObject;
            BuildPartChoices(_tuningView.transform, contentWidth);
            BuildDriverChoices(_driverView.transform, contentWidth);
            _purchasePortrait = Rect(_purchaseView.transform, "Purchase portrait", (contentWidth - 300) / 2,
                0, 300, 134).gameObject.AddComponent<RawImage>();
            _purchasePortrait.raycastTarget = false;
            _purchaseName = FitLine(Label(_purchaseView.transform, "", 0, 135, contentWidth, 37, 28, White,
                TextAnchor.MiddleCenter), 18);
            Label(_purchaseView.transform, "Keep this car and unlock performance upgrades.",
                4, 173, contentWidth - 8, 46, 15, Muted, TextAnchor.MiddleCenter);
            _spendHint = FitLine(Label(root, "", inset, 313, contentWidth, 28, 14, Accent, TextAnchor.MiddleCenter), 11);
            var backWidth = Mathf.Max(84, contentWidth * .28f);
            ActionButton(root, "Leave workshop", "Back", inset, 349, backWidth, 46, () => ShowCustomization(false), GarageTile, White);
            _spendButton = ActionButton(root, "Apply workshop choice", "", inset + backWidth + 8, 349,
                contentWidth - backWidth - 8, 46, ApplyWorkshopChoice, Primary, Ink);
            _spendLabel = FitLine(Label(_spendButton.transform, "", 6, 0, contentWidth - backWidth - 20, 46, 16,
                Ink, TextAnchor.MiddleCenter), 12);
        }

        private void BuildPartChoices(Transform root, float width)
        {
            for (var i = 0; i < _partChoices.Length; i++)
            {
                var part = (GaragePart)i;
                var card = _partChoices[i] = ActionButton(root, "Tune " + part, "", 0, i * 77, width, 69,
                    () => { _selectedPart = part; RefreshCustomization(); }, GarageTile, White);
                var caption = FitLine(Label(card.transform, part.ToString(), 13, 6, 95, 26, 18, White), 13);
                caption.font = _mediumFont;
                _partCosts[i] = FitLine(Label(card.transform, "", width - 118, 6, 105, 25, 15,
                    PremiumAccent, TextAnchor.MiddleRight), 12);
                _partStats[i] = FitLine(Label(card.transform, "", 13, 34, width - 26, 27, 14, Muted), 11);
                for (var n = 0; n < GarageEconomy.MaxLevel; n++)
                {
                    var strip = Shape(card.transform, "Upgrade level " + (n + 1), 108 + n * 18, 16, 15, 7,
                        RacingHudGraphic.Shape.Panel, GarageSlate);
                    strip.cornerRadius = 2;
                    strip.strokeWidth = 0;
                    _partLevels[i,n] = strip;
                }
            }
        }

        private void BuildDriverChoices(Transform root, float width)
        {
            var photoWidth = Mathf.Min(148f, width * .44f);
            var portrait = Shape(root, "Driver background", 0, 0, photoWidth, photoWidth,
                RacingHudGraphic.Shape.Panel, SelectedColor);
            portrait.gameObject.AddComponent<Mask>();
            var image = Rect(portrait.transform, "Driver portrait", 0, 0, photoWidth, photoWidth).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            _portraitStudio = image.gameObject.AddComponent<GarageDriverPortrait>();
            var driverX = photoWidth + 12;
            for (var i = 0; i < _drivers.Length; ++i)
            {
                var character = i;
                var name = VehicleCabinOccupant.Characters[i];
                _drivers[i] = ActionButton(root, "Choose " + name, name, driverX, i * 51, width - driverX, 45,
                    () => SetDriverStyle(VehicleCabinOccupant.Outfit, character), GarageTile, White);
            }
            _outfitLabel = FitLine(Label(root, "", 0, 154, width, 24, 15, White), 12);
            var spacing = width / _outfits.Length;
            for (var i = 0; i < _outfits.Length; ++i)
            {
                var outfit = i;
                var button = ActionButton(root, "Outfit " + VehicleCabinOccupant.Outfits[i], "",
                    i * spacing, 181, spacing - 4, 44, () => SetDriverStyle(outfit, VehicleCabinOccupant.Character),
                    i == 0 ? GarageTile : VehicleCabinOccupant.Fabrics[i], White);
                _outfits[i] = (RacingHudGraphic)button.targetGraphic;
                if (i == 0) Glyph(button.transform, RacingHudGraphic.Symbol.Recover, (spacing - 22) / 2, 13, 18, White);
            }
        }

        private void SetDriverStyle(int outfit, int character)
        {
            if (_session.Garage.SetDriverLook(outfit, character)) RefreshCustomization();
        }

        private void RefreshWorkshop(GarageVehicle ride)
        {
            var driver = _garagePage == GaragePage.Driver;
            var owned = GarageEconomy.Owns(ride);
            _driverView.SetActive(driver);
            _tuningView.SetActive(!driver && owned);
            _purchaseView.SetActive(!driver && !owned);
            SetText(_workshopHeading, driver ? "Driver" : owned ? "Performance" : "Buy car");
            SetText(_workshopVehicle, driver ? "All cars" : GarageName(ride.displayName));
            SetText(_workshopBalance, CoastWallet.Balance.ToString("N0"));
            _workshopBalance.transform.parent.gameObject.SetActive(!driver);
            _helmetToggle.gameObject.SetActive(driver);
            _spendButton.interactable = true;
            _spendButton.targetGraphic.color = Primary;
            _spendLabel.color = Ink;
            _spendHint.color = Accent;
            if (driver)
            {
                SetText(_helmetToggle.GetComponentInChildren<Text>(), VehicleCabinOccupant.Helmet ? "Helmet on" : "Helmet off");
                TintGarageTab(_helmetToggle, VehicleCabinOccupant.Helmet, Accent);
                _portraitStudio.Capture();
                for (var i = 0; i < _drivers.Length; i++) TintGarageTab(_drivers[i], i == VehicleCabinOccupant.Character, Accent);
                for (var i = 0; i < _outfits.Length; i++)
                {
                    _outfits[i].borderColor = i == VehicleCabinOccupant.Outfit ? Accent : GarageSlate;
                    _outfits[i].strokeWidth = i == VehicleCabinOccupant.Outfit ? 4f : 1f;
                    _outfits[i].SetVerticesDirty();
                }
                SetText(_outfitLabel, "Outfit   /   " + VehicleCabinOccupant.Outfits[VehicleCabinOccupant.Outfit]);
                SetText(_spendHint, "Saved for every car in your garage");
                SetText(_spendLabel, "Done");
                return;
            }

            if (owned) RefreshParts(ride);
            else
            {
                _purchasePortrait.texture = Resources.Load<Texture2D>("FleetCards/" + ride.id);
                SetText(_purchaseName, GarageName(ride.displayName));
            }

            var cost = owned ? GarageEconomy.Cost(ride, _selectedPart) : GarageEconomy.Price(ride);
            var remaining = CoastWallet.Balance - cost;
            _spendButton.interactable = cost > 0 && remaining >= 0;
            SetText(_spendLabel, cost == 0 ? "Fully upgraded" : (owned ? "Install" : "Buy") + $"  ·  {cost:N0} credits");
            SetText(_spendHint, cost == 0 ? "All three levels installed" : remaining < 0
                ? $"Earn {-remaining:N0} more {(remaining == -1 ? "credit" : "credits")} in races or missions"
                : $"After purchase   ·   {CarCrashHudInput.Credits(remaining)}");
            if (_spendButton.interactable) return;
            _spendButton.targetGraphic.color = GarageTile;
            _spendLabel.color = White;
            if (remaining < 0) _spendHint.color = PremiumAccent;
        }

        private void RefreshParts(GarageVehicle ride)
        {
            for (var i = 0; i < _partChoices.Length; i++)
            {
                var part = (GaragePart)i;
                var level = GarageEconomy.Level(ride, part);
                var cost = GarageEconomy.Cost(ride, part);
                var surface = (RacingHudGraphic)_partChoices[i].targetGraphic;
                surface.borderColor = part == _selectedPart ? Accent : BorderColor;
                surface.color = part == _selectedPart ? SelectedColor : GarageSlate;
                surface.SetVerticesDirty();
                SetText(_partCosts[i], cost == 0 ? "Max" : $"{cost:N0} credits");
                for (var n = 0; n < GarageEconomy.MaxLevel; n++)
                    _partLevels[i,n].color = n < level ? Accent : new Color32(79, 107, 109, 255);
                var next = ride.Variant(ride.id, ride.displayName, ride.category, ride.description);
                if (cost > 0) GarageEconomy.Improve(next, part);
                SetText(_partStats[i], part switch
                {
                    GaragePart.Engine => $"{ride.topSpeed:0} → {next.topSpeed:0} km/h    ·    Accel. {ride.acceleration:0.0} → {next.acceleration:0.0}",
                    GaragePart.Handling => $"Steering angle    {ride.steering:0}° → {next.steering:0}°",
                    _ => cost > 0 ? $"Damage blocked    {ride.DamageReduction:P0} → {next.DamageReduction:P0}" :
                        $"Blocks {ride.DamageReduction:P0} of impact damage"
                });
            }
        }

        private void ApplyWorkshopChoice()
        {
            if (_garagePage == GaragePage.Driver)
            {
                ShowCustomization(false);
                return;
            }
            var garage = _session.Garage;
            if (GarageEconomy.Owns(garage.Current)) garage.TryTune(_selectedPart);
            else if (_session.PurchaseSelectedRide())
            {
                ShowCustomization(false);
                return;
            }
            RefreshGarageCatalog();
            RefreshCustomization();
        }
    }
}

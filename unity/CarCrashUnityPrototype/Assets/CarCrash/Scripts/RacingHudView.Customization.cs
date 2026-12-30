using UnityEngine;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView
    {
        private static readonly string[] UpgradeTabs = { "Wheels", "Lights", "Body" };
        // Paint uses the existing per-car palette rather than an upgrade index.
        private static readonly GarageUpgrade?[][] UpgradeGroups =
        {
            new GarageUpgrade?[] { GarageUpgrade.Wheels, GarageUpgrade.RimFinish, GarageUpgrade.Sidewalls },
            new GarageUpgrade?[] { GarageUpgrade.Headlights, GarageUpgrade.AuxiliaryLights, GarageUpgrade.WindowTint },
            new GarageUpgrade?[] { null, GarageUpgrade.PaintFinish, GarageUpgrade.BodyKit, GarageUpgrade.Livery }
        };

        private sealed class StyleChoice
        {
            public Button Button;
            public GaragePartIcon Icon;
            public RacingHudGraphic Paint, Lock;
            public GameObject Check;
        }

        private sealed class StyleRow
        {
            public int GroupIndex;
            public Transform Root;
            public Text Title, Value;
            public StyleChoice[] Choices;
        }

        private GameObject _garageStockView, _garageCustomizationView;
        private Text _customizationVehicle;
        private readonly Button[] _upgradeTabs = new Button[UpgradeTabs.Length];
        private readonly StyleRow[] _styleRows = new StyleRow[4];
        private Button _wholeCar, _closeUp;
        private int _upgradeTab, _focusRow;
        private bool _detailView;
        private Rect _styleViewport;
        public bool CustomizationVisible { get; private set; }

        private void BuildCustomization(Transform showroom)
        {
            _garageCustomizationView = Group(showroom, "Garage customization");
            var shortPanel = _compactWide || _portrait;
            var edge = shortPanel ? 12f : 26f;
            var pad = shortPanel ? 14f : 22f;
            var width = _portrait ? Mathf.Min(_width - 24f, 504f) : Mathf.Min(438f, _width * .49f - 12f);
            var height = Mathf.Min(_height - edge * 2, shortPanel ? 450f : 578f);
            var x = _portrait ? (_width - width) * .5f : edge;
            var y = _portrait ? _height - height - edge : (_height - height) * .5f;
            var panel = Shape(_garageCustomizationView.transform, "Garage upgrade panel", x, y, width, height,
                RacingHudGraphic.Shape.Panel, new Color32(10, 20, 35, 252));
            panel.cornerRadius = 22f;
            panel.raycastTarget = true;
            panel.borderColor = InstrumentRim;
            var parent = panel.transform;
            var inner = width - 2 * pad;
            var header = shortPanel ? 64f : 86f;
            var tabHeight = shortPanel ? 42f : 48f;
            var action = shortPanel ? 44f : 54f;

            Glyph(parent, RacingHudGraphic.Symbol.Sliders, pad, shortPanel ? 10 : 19, 16f, Accent);
            Label(parent, "CUSTOMIZE", pad + 23, shortPanel ? 7 : 16, inner - 130, 22, 13, Accent).font = _mediumFont;
            _customizationVehicle = FitLine(Label(parent, "", pad, shortPanel ? 24 : 36, inner - 108, shortPanel ? 32 : 38,
                shortPanel ? 24 : 30, Frost), 15);
            var reset = IconAction(parent, "Reset style tab", Units(16) > 20 ? "Reset" : "Reset tab", RacingHudGraphic.Symbol.Recover,
                width - pad - 106, (header - 42) * .5f, 106, 42, ResetStyleTab);
            reset.targetGraphic.color = GarageTile;
            var tabs = Shape(parent, "Part categories", pad, header, inner, tabHeight, RacingHudGraphic.Shape.Panel, GarageTile);
            tabs.strokeWidth = 0;
            tabs.cornerRadius = 13;
            var tabWidth = (inner - 6f) / UpgradeTabs.Length;
            for (var i = 0; i < UpgradeTabs.Length; i++)
            {
                var tab = i;
                var button = _upgradeTabs[i] = ActionButton(tabs.transform, "Customize " + UpgradeTabs[i], UpgradeTabs[i],
                    3 + i * tabWidth, 3, tabWidth, tabHeight - 6, () => SelectStyleTab(tab), GarageTile, White);
                var graphic = (RacingHudGraphic)button.targetGraphic;
                graphic.strokeWidth = 0;
                graphic.cornerRadius = 10f;
                FitLine(button.GetComponentInChildren<Text>(), 12).font = _mediumFont;
            }
            var rowsY = header + tabHeight + (shortPanel ? 6 : 13);
            var footer = height - pad - action;
            var space = footer - rowsY - (shortPanel ? 3 : 9);
            // Keep the small paint row and three part rows alive when changing tabs.
            for (var i = 0; i < _styleRows.Length; i++)
            {
                var row = _styleRows[i] = new StyleRow { Root = Rect(parent, "Finish options " + i, pad, rowsY, inner, space) };
                row.Value = FitLine(Label(row.Root, "", inner * .42f, 0, inner * .58f, 24, 15, Accent, TextAnchor.MiddleRight), 11);
                row.Value.font = _mediumFont;
                var label = FitLine(Label(row.Root, "", 0, 0, inner * .41f, 24, 16, Frost), 11);
                label.font = _mediumFont;
                row.Title = label;
                row.Choices = new StyleChoice[i == 3 ? CarCrashHudInput.PaintColors.Length : 5];
                for (var j = 0; j < row.Choices.Length; j++)
                {
                    int option = j;
                    var choice = row.Choices[j] = new StyleChoice();
                    choice.Button = ActionButton(row.Root, $"Style choice {i + 1}.{j + 1}", "", 0, 24, 50, 50,
                        () => ChooseStyle(row.GroupIndex, option), GarageTile, White);
                    var tile = (RacingHudGraphic)choice.Button.targetGraphic;
                    tile.cornerRadius = 11;
                    if (i != 3)
                    {
                        choice.Icon = Rect(tile.transform, "Part illustration", 0, 0, 50, 50).gameObject.AddComponent<GaragePartIcon>();
                    }
                    else
                    {
                        var swatch = Shape(tile.transform, "Paint sample", 0, 0, 36, 36,
                            RacingHudGraphic.Shape.Circle, CarCrashHudInput.PaintColors[j]);
                        swatch.strokeWidth = 1;
                        swatch.borderColor = new Color(1f, 1f, 1f, .48f);
                        choice.Paint = swatch;
                        if (j == row.Choices.Length - 1)
                        {
                            var mark = Shape(swatch.transform, "Gold lock", 0, 0, 16, 16, RacingHudGraphic.Shape.Icon, Ink);
                            mark.symbol = RacingHudGraphic.Symbol.Lock;
                            choice.Lock = mark;
                        }
                    }
                    var badge = Shape(tile.transform, "Chosen", 0, 3, 15, 15, RacingHudGraphic.Shape.Circle, Accent);
                    badge.strokeWidth = 0;
                    Glyph(badge.transform, RacingHudGraphic.Symbol.Check, 2, 2, 11, Ink);
                    choice.Check = badge.gameObject;
                }
            }
            _rowArea = new Rect(pad, rowsY, inner, space);
            var backWidth = inner * .34f;
            ActionButton(parent, "Discard style", "Cancel", pad, footer, backWidth, action,
                () => ShowCustomization(false), GarageTile, Frost);
            ActionButton(parent, "Close ride customization", "Save style", pad + backWidth + 10f, footer,
                inner - backWidth - 10f, action, () => SetCustomization(false, true), Primary, Ink, 18);

            var barY = (_portrait ? y : _height) - (shortPanel ? 63 : 84);
            var previewLeft = _portrait ? 0 : x + width + 10;
            var previewWidth = _width - previewLeft;
            var barWidth = Mathf.Min(previewWidth - 14f, 342f);
            var bar = Shape(_garageCustomizationView.transform, "Inspect vehicle", previewLeft + (previewWidth - barWidth) * .5f,
                barY, barWidth, 52, RacingHudGraphic.Shape.Panel, GarageDeck);
            bar.cornerRadius = 20f;
            var half = (barWidth - 104) * .5f;
            IconAction(bar.transform, "Inspect car left", "", RacingHudGraphic.Symbol.ArrowLeft, 4, 4, 44, 44, () => OrbitStyle(-32));
            IconAction(bar.transform, "Inspect car right", "", RacingHudGraphic.Symbol.ArrowRight, barWidth - 48, 4, 44, 44, () => OrbitStyle(32));
            _wholeCar = ActionButton(bar.transform, "Full car view", "Full car", 52, 4, half, 44, () => SetStyleZoom(false), GarageTile, Frost);
            _closeUp = ActionButton(bar.transform, "Part detail view", Units(16) > 20 ? "Detail" : "Close-up", 52 + half, 4, half, 44, () => SetStyleZoom(true), GarageTile, Frost);
            foreach (var button in bar.GetComponentsInChildren<Button>())
            {
                ((RacingHudGraphic)button.targetGraphic).strokeWidth = 0f;
                FitLine(button.GetComponentInChildren<Text>(), 12).font = _mediumFont;
            }
            var area = Screen.safeArea;
            var bottom = _portrait ? _height - barY : 0f;
            _styleViewport = new Rect((area.xMin + area.width * previewLeft / _width) / Screen.width,
                (area.yMin + area.height * bottom / _height) / Screen.height,
                area.width * previewWidth / (_width * Screen.width), area.height * (1f - bottom / _height) / Screen.height);

            BuildGarageWorkshop(showroom, x, _portrait ? width : Mathf.Min(width, 392f));
            ShowCustomization(CustomizationVisible);
        }

        private Rect _rowArea;

        public void ShowCustomization(bool open) => SetCustomization(open, false);

        private void SetCustomization(bool open, bool save)
        {
            var styling = _garagePage == GaragePage.Style;
            if (!open && styling && CustomizationVisible)
            {
                _session.FinishStyle(save);
                _session.CameraRig.FrameStyle(null);
            }
            if (open && styling && !CustomizationVisible)
            {
                _upgradeTab = _focusRow = 0;
                _detailView = false;
            }
            CustomizationVisible = open && _session.Garage?.Current != null;
            _garageStockView.SetActive(!CustomizationVisible);
            _garageCustomizationView.SetActive(CustomizationVisible && styling);
            _workshopView.SetActive(CustomizationVisible && !styling);
            if (!CustomizationVisible) _garagePage = GaragePage.Style;
            else
            {
                RefreshCustomization();
                if (styling) SetStyleZoom(_detailView);
            }
        }

        private void OrbitStyle(float angle) => _session.CameraRig.RotateShowcase(angle);

        private void SelectStyleTab(int tab)
        {
            _upgradeTab = tab;
            _focusRow = 0;
            RefreshCustomization();
            SetStyleZoom(_detailView);
        }

        private void SetStyleZoom(bool detail)
        {
            _detailView = detail;
            var part = UpgradeGroups[_upgradeTab][_focusRow] ?? GarageUpgrade.PaintFinish;
            _session.CameraRig.FrameStyle(_styleViewport, part, detail);
            TintGarageTab(_wholeCar, !detail, Accent);
            TintGarageTab(_closeUp, detail, Accent);
        }

        private void ResetStyleTab()
        {
            foreach (var part in UpgradeGroups[_upgradeTab])
                _session.PreviewStyle(part, part.HasValue ? 0 : _session.Garage.Current.defaultPaint);
            RefreshCustomization();
            SetStyleZoom(_detailView);
        }

        private void ChooseStyle(int row, int option)
        {
            var part = UpgradeGroups[_upgradeTab][row];
            if (!part.HasValue && !CarCrashHudInput.PaintUnlocked(option))
            {
                SetText(_styleRows[3].Value, "Earn an Impact Run gold");
                return;
            }
            _session.PreviewStyle(part, option);
            var changedPart = _focusRow != row;
            _focusRow = row;
            RefreshCustomization();
            if (changedPart || part == GarageUpgrade.BodyKit)
                SetStyleZoom(_detailView);
        }

        public void RefreshCustomization()
        {
            var garage = _session.Garage;
            if (!CustomizationVisible || _garageCustomizationView == null || garage?.Current == null) return;
            var vehicle = garage.Current;
            if (_garagePage != GaragePage.Style)
            {
                RefreshWorkshop(vehicle);
                return;
            }
            SetText(_customizationVehicle, GarageName(vehicle.displayName));
            for (var i = 0; i < _upgradeTabs.Length; i++)
                TintGarageTab(_upgradeTabs[i], i == _upgradeTab, Accent);
            var group = UpgradeGroups[_upgradeTab];
            _styleRows[3].Root.gameObject.SetActive(!group[0].HasValue);
            var nextPart = 0;
            var rowHeight = _rowArea.height / group.Length;
            for (var i = 0; i < group.Length; i++)
            {
                var part = group[i];
                var paint = !part.HasValue;
                var row = _styleRows[paint ? 3 : nextPart++];
                row.GroupIndex = i;
                var options = paint ? CarCrashHudInput.PaintNames : GarageCustomization.Options(vehicle.id, part.Value);
                var selected = paint ? _session.PaintIndex : garage.GetUpgrade(part.Value);
                SetText(row.Title, paint ? "Paint color" : GarageCustomization.Label(part.Value));
                SetText(row.Value, paint ? TitleCase(options[selected]) : options[selected]);
                ((RectTransform)row.Root).anchoredPosition = new Vector2(_rowArea.x, -_rowArea.y - rowHeight * i);
                float gap = _rowArea.width < 340f ? 5f : 8f;
                var w = (_rowArea.width - (options.Count - 1) * gap) / options.Count;
                var h = rowHeight - (rowHeight < 85 ? 27 : 33);
                for (int j = 0; j < row.Choices.Length; j++)
                {
                    var choice = row.Choices[j];
                    var tile = (RacingHudGraphic)choice.Button.targetGraphic;
                    tile.gameObject.SetActive(j < options.Count);
                    if (j >= options.Count) continue;
                    tile.rectTransform.anchoredPosition = new Vector2((w + gap) * j, -24);
                    tile.rectTransform.sizeDelta = new Vector2(w, h);
                    tile.color = selected == j ? new Color32(27, 66, 77, 255) : GarageSlate;
                    tile.strokeWidth = selected == j ? 2 : 1;
                    tile.borderColor = selected == j ? Accent : InstrumentRim;
                    tile.SetVerticesDirty();
                    choice.Check.SetActive(selected == j);
                    ((RectTransform)choice.Check.transform).anchoredPosition = new Vector2(w - 18, -3);
                    if (paint)
                    {
                        var d = Mathf.Min(Mathf.Min(h - 8, w - 10), 40f);
                        choice.Paint.rectTransform.anchoredPosition = new Vector2((w - d) / 2, (d - h) / 2);
                        choice.Paint.rectTransform.sizeDelta = new Vector2(d, d);
                        if (choice.Lock != null)
                        {
                            choice.Lock.rectTransform.anchoredPosition = new Vector2(d / 2 - 8, 8 - d / 2);
                            choice.Lock.gameObject.SetActive(!CarCrashHudInput.PaintUnlocked(j));
                        }
                    }
                    else
                    {
                        choice.Icon.rectTransform.anchoredPosition = new Vector2(4, -4);
                        choice.Icon.rectTransform.sizeDelta = new Vector2(w - 8, h - 8);
                        choice.Icon.SetPart(part.Value, j, garage, CarCrashHudInput.PaintColors[_session.PaintIndex]);
                    }
                }
            }
        }
    }
}

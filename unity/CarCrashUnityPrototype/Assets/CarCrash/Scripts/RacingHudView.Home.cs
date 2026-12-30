using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView
    {
        private Text _homeRide, _homeClass, _homeCoins, _homeChapter, _homeTime;
        private GameObject _dailyDot;
        private DateTime _homeDay;
        private CityLightingRig.TimeOfDay _shownTime;
        private static readonly Color Frost = new Color32(244, 248, 255, 255);
        private static readonly Color Mist = new Color32(176, 193, 215, 255);
        private static readonly Color NightPanel = new Color32(17, 28, 46, 247);
        private static readonly Color Energy = new Color32(255, 103, 72, 255);

        private void BuildHome(Transform root)
        {
            var pad = _portrait ? 20f : _compactWide ? 24f : 42f;
            var wide = !_portrait;
            var tight = _compactWide || _height < 650;
            float w = Mathf.Min(_width - pad * 2, wide ? Mathf.Min(475, _width * .415f) : 610);
            float x = wide ? pad : (_width - w) * .5f;
            var right = _width - pad;
            Shape(root, "Cinematic fade", -100, -80, _width + 200, _height + 160,
                RacingHudGraphic.Shape.HomeShade, Color.white).showroom = wide;
            PlaceLogo(root, "Coastal Circuit home logo", x, 14, Mathf.Min(w*.42f, tight ? 114 : 151));
            const float size = 44;
            float top = tight ? 15 : 23;
            void Utility(string key, float left, float y, RacingHudGraphic.Symbol symbol, UnityAction action)
            {
                var b = ActionButton(root,key,"",left,y,size,size,action,NightPanel,Frost);
                var rim = (RacingHudGraphic)b.targetGraphic;
                rim.cornerRadius = 22; rim.borderColor = new Color(1,1,1,.19f);
                Glyph(b.transform,symbol,10,10,24,Frost);
            }
            Utility("Home settings",right-size,top,RacingHudGraphic.Symbol.Sliders,()=>ShowSettings(true));
            Utility("Home driving guide",right-2*size-6,top,RacingHudGraphic.Symbol.Guide,()=>ShowHelp(true));
            var cashWidth = Mathf.Min(178, right - 2*size - 12 - x - Mathf.Min(w*.42f,151) - 6);
            _homeCoins = FitLine(Label(root,"",right - 2*size - 12 - cashWidth,top,cashWidth,44,
                17,CoastalHudTheme.Amber,TextAnchor.MiddleRight),11);
            var heroY = tight ? _height - 175 : _height - 212;
            var titleY = wide ? Mathf.Min(_height*.27f,heroY-115) : _height*.141f;
            var textWidth = w;
            Shape(root,"Speed lines",x,titleY+5,27,13,RacingHudGraphic.Shape.RaceStripe,Energy);
            _homeClass = FitLine(Label(root,"",x+34,titleY,textWidth-34,22,13,Mist),11);
            _homeRide = FitLine(Label(root,"",x-2,titleY+20,textWidth,wide && !tight ? 62 : 49,wide && !tight ? 48 : 35,Frost),16);
            _homeRide.fontStyle = FontStyle.BoldAndItalic;
            _homeTime = FitLine(Label(root,"",x,titleY+(wide && !tight ? 85 : 69),textWidth,21,14,Frost),11);
            _homeTime.font = _mediumFont;

            var heroH = tight ? 55f : 70f;
            var career = ActionButton(root,"Career","",x,heroY,w,heroH,OpenCareer,Energy,Ink);
            var panel = (RacingHudGraphic)career.targetGraphic;
            panel.cornerRadius = 10; panel.strokeWidth = 0;
            Shape(panel.transform,"Track stripes",w-128,0,116,heroH,RacingHudGraphic.Shape.RaceStripe,new Color(1f,1f,1f,.14f));
            FitLine(Label(panel.transform,"CAREER",18,tight ? 2 : 7,w-80,36,26,new Color32(19,20,29,255)),18).fontStyle=FontStyle.BoldAndItalic;
            _homeChapter=FitLine(Label(panel.transform,"",19,tight ? 32 : 42,w-70,23,14,Ink),11);
            _homeChapter.font=_mediumFont;
            Glyph(panel.transform,RacingHudGraphic.Symbol.ArrowRight,w-48,(heroH-31)*.5f,31,Ink);

            var rowY=heroY+heroH+7;
            var quick=ActionButton(root,"Quick play","",x,rowY,w,45,OpenQuick,NightPanel,Frost);
            var quickRim=(RacingHudGraphic)quick.targetGraphic;
            quickRim.cornerRadius=10;
            quickRim.rectTransform.sizeDelta=new Vector2(w,45);
            FitLine(Label(quick.transform,"Quick play",18,0,w-72,45,17,Frost),12).name="Quick play caption";
            Glyph(quick.transform,RacingHudGraphic.Symbol.Flag,w-43,11,23,Accent);
            var navY = rowY + (tight ? 46 : 55);
            var slot = w/3;
            Transform Dock(string key, string title,int i,RacingHudGraphic.Symbol symbol,UnityAction action)
            {
                var button=ActionButton(root,key,"",x+slot*i,navY+4,slot,61,action,Color.clear,Frost);
                var t=button.transform;
                Glyph(t,symbol,(slot-24)*.5f,6,24,Frost);
                var caption=FitLine(Label(t,title,1,31,slot-2,22,13,Mist,TextAnchor.MiddleCenter),10);
                caption.name=key+" caption";
                caption.font=_mediumFont;
                return t;
            }
            Dock("Open garage","Garage",0,RacingHudGraphic.Symbol.Garage,_session.OpenGarage);
            var rewards=Dock("Daily rewards","Daily rewards",1,RacingHudGraphic.Symbol.Gift,OpenRewards);
            _dailyDot=Shape(rewards,"Available",slot*.5f+10,5,8,8,RacingHudGraphic.Shape.Circle,Energy).gameObject;
            Dock("Wi-Fi race","Multiplayer",2,RacingHudGraphic.Symbol.Network,OpenDuel);
        }

        private void StartDaily()
        {
            CloseHub();
            _session.StartTimeTrial();
            _session.ToggleDailyTrial();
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

        private void RefreshHome()
        {
            var current = _session.Garage?.Current;
            _homeDay = DateTime.UtcNow.Date;
            _shownTime = CityLightingRig.CurrentTime;
            SetText(_homeRide,current?.displayName.ToUpperInvariant() ?? "ROADBREAKER GT");
            SetText(_homeClass,current?.category.ToUpperInvariant() ?? "PERFORMANCE COUPE");
            SetText(_homeCoins,CarCrashHudInput.Credits(CoastWallet.Balance));
            var id = CoastCareer.Recommended;
            SetText(_homeChapter,CoastCareer.Done(id) ? "All 60 missions complete" :
                $"Chapter {id / 10 + 1:00}    /    {CoastCareer.Event(id).Title}");
            _dailyDot.SetActive(CoastDaily.CanClaim(CoastDaily.Today));
            SetText(_homeTime,$"{_session.vehicle.maxSpeedKmh:0} km/h    /    {(current?.allWheelDrive == true ? "AWD" : "RWD")}    /    {_shownTime}" +
                (CoastalDrive.RainEnabled ? "  +  Rain" : ""));
        }
    }
}

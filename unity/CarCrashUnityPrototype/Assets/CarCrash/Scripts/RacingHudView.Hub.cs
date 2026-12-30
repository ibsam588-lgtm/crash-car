using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView
    {
        private enum Page { None, Career, Rewards, Duel, Quick }
        private Page _page;
        private GameObject _hub;
        private int _selectedEvent, _hubDay, _route, _claimed;
        private string _address="", _pin="", _notice="";
        private bool _joining, _enterPin;
        private Text _addressDisplay;
        public bool HubVisible => _page != Page.None;

        public void CloseHub(bool leave = true)
        {
            if (leave) _session.LeaveDuel();
            _page=Page.None;
            ClearHub();
            RefreshHome();
        }

        private void ClearHub()
        {
            if (_hub == null) return;
            _hub.SetActive(false);
            Destroy(_hub);
        }

        public void OpenCareer() => OpenCareerAt(CoastCareer.Recommended);

        internal void OpenCareerAt(int index)
        {
            _page=Page.Career;
            _selectedEvent=CoastCareer.Available(index) ? index : CoastCareer.Recommended;
            DrawHub();
        }
        private void OpenQuick()
        {
            _page=Page.Quick;
            DrawHub();
        }
        private void OpenRewards()
        {
            _page=Page.Rewards;
            _claimed=0;
            DrawHub();
        }
        private void OpenDuel()
        {
            _page=Page.Duel;
            _joining=false;
            _notice="";
            DrawHub();
        }

        private void DrawHub()
        {
            ClearHub();
            if (!HubVisible) return;
            _hubDay=CoastDaily.Today;
            _hub=Group(_safe,"Event center");
            Dim(_hub.transform);
            var width=Mathf.Min(_width-24,590);
            var height=Mathf.Min(_height-20,_page==Page.Quick ? 418 : _portrait ? _page==Page.Duel ? 527 : 564 : 525);
            var sheet=Shape(_hub.transform,"Event sheet",(_width-width)*.5f,(_height-height)*.5f,
                width,height,RacingHudGraphic.Shape.Panel,new Color32(15,25,41,255));
            sheet.borderColor=new Color(.5f,.7f,.95f,.4f);
            var parent=sheet.transform;
            var w=width-32;
            var title=_page==Page.Quick ? "Quick play" : _page==Page.Career ? "Career" : _page==Page.Rewards ? "Daily rewards" : "Wi-Fi race";
            FitLine(Label(parent,title,16,14,w*.54f,38,27,Frost),16);
            FitLine(Label(parent,CarCrashHudInput.Credits(CoastWallet.Balance),16+w*.53f,11,w*.47f-52,40,16,
                CoastalHudTheme.Amber,TextAnchor.MiddleRight),11);
            HubButton(parent,"Close events","X",w-27,11,44,42,()=>CloseHub());
            Rule(parent,16,64,w);
            var content=Rect(parent,"Event content",16,69,w,height-82);
            var h=height-82;
            if (_page==Page.Career) CareerPage(content,w,h);
            if (_page==Page.Rewards) RewardsPage(content,w,h);
            if (_page==Page.Duel) DuelPage(content,w,h);
            if (_page==Page.Quick)
            {
                void Mode(string name,string title,string detail,int i,RacingHudGraphic.Symbol symbol,UnityAction start)
                {
                    var tile=HubButton(content,name,"",0,10+i*81,w,71,()=>{CloseHub();start();});
                    var panel=(RacingHudGraphic)tile.targetGraphic;
                    panel.color=GarageSlate;
                    Glyph(tile.transform,symbol,14,20,30,Accent);
                    FitLine(Label(tile.transform,title,59,7,w-98,29,20,Frost),12).name=name+" caption";
                    FitLine(Label(tile.transform,detail,59,35,w-76,25,14,Mist),10).font=_mediumFont;
                    Glyph(tile.transform,RacingHudGraphic.Symbol.ArrowRight,w-38,20,23,Mist);
                }
                Mode("Free Drive","Free Drive","Stunt jumps, police chases and points",0,RacingHudGraphic.Symbol.Compass,_session.StartFreeDrive);
                Mode("Impact Run","Impact Run","Smash targets and cross the finish",1,RacingHudGraphic.Symbol.Burst,_session.StartImpactRun);
                Mode("Race mode","Street race","Beat three rivals across four routes",2,RacingHudGraphic.Symbol.Flag,_session.StartTimeTrial);
                Mode("Today’s race","Daily race",TimeTrialCareer.Levels[TimeTrialCareer.DailyLevel(DateTime.UtcNow)].Name+"   /   Solo trial",
                    3,RacingHudGraphic.Symbol.Flag,StartDaily);
            }
        }

        private Button HubButton(Transform t,string key,string title,float x,float y,float w,float h,UnityAction action,
            bool primary=false)
        {
            var b=ActionButton(t,key,"",x,y,w,h,action,primary ? Energy : GarageTile,Frost);
            var g=(RacingHudGraphic)b.targetGraphic;
            g.rectTransform.sizeDelta=new Vector2(w,h);
            g.cornerRadius=9;
            FitLine(Label(b.transform,title,5,0,w-10,h,primary ? 18 : 16,primary ? Ink : Frost,TextAnchor.MiddleCenter),11);
            return b;
        }

        private void CareerPage(Transform t,float w,float h)
        {
            int chapter=_selectedEvent/10;
            void Change(int offset)
            {
                _selectedEvent=((chapter+offset+6)%6)*10;
                while(CoastCareer.Done(_selectedEvent) && _selectedEvent%10<9) _selectedEvent++;
                DrawHub();
            }
            HubButton(t,"Previous district","<",0,9,46,45,()=>Change(-1));
            HubButton(t,"Next district",">",w-46,9,46,45,()=>Change(1));
            var count=CoastCareer.Stars(chapter);
            FitLine(Label(t,$"CHAPTER  {chapter+1:00}   /   06     /     {count} of 10",52,2,w-104,22,12,Accent,TextAnchor.MiddleCenter),10);
            FitLine(Label(t,CoastCareer.Chapters[chapter],52,22,w-104,32,22,Frost,TextAnchor.MiddleCenter),14);
            float cell=(w-24)/5;
            var row=Mathf.Min(72,(h-271)*.5f);
            for(int i=0;i<10;i++)
            {
                int index=chapter*10+i;
                bool passed=CoastCareer.Done(index);
                var x=(cell+6)*(i%5);
                var y=66+(row+6)*(i/5);
                var tile=HubButton(t,"Event "+(index+1),"",x,y,cell,row,()=>{_selectedEvent=index;DrawHub();});
                var graphic=(RacingHudGraphic)tile.targetGraphic;
                var selected=index==_selectedEvent;
                if (!selected && !passed && index==CoastCareer.Recommended)
                    Solid(tile.transform,"Recommended mission",cell*.3f,4,cell*.4f,3,Energy);
                graphic.color=selected ? Accent : passed ? SelectedColor : GarageSlate;
                graphic.borderColor=passed ? Accent : BorderColor;
                FitLine(Label(tile.transform,$"{index+1:00}",0,1,cell,row-13,21,selected ? Ink : Frost,TextAnchor.MiddleCenter),12);
                var item=CoastCareer.Event(index);
                var mode=passed ? "DONE" : item.Trial ? "RACE" : item.Course ? "IMPACT" : "CITY";
                FitLine(Label(tile.transform,mode,2,row-22,cell-4,18,11,selected ? Ink : passed ? Accent : Mist,TextAnchor.MiddleCenter),8);
            }
            var e=CoastCareer.Event(_selectedEvent);
            var infoY=84+row*2;
            var info=Shape(t,"Mission details",0,infoY,w,h-64-infoY,RacingHudGraphic.Shape.Panel,GarageSlate).transform;
            var route=e.Course ? "   /   "+ImpactCourse.Catalog[e.Route].Name : "";
            FitLine(Label(info,e.Mode.ToUpperInvariant()+route,13,8,w-140,24,13,Accent),10);
            FitLine(Label(info,CoastCareer.Done(e.Index) ? "Cleared" : $"+{e.Reward:N0} credits",w-124,8,111,24,15,
                CoastalHudTheme.Amber,TextAnchor.MiddleRight),10);
            FitLine(Label(info,e.Title,13,34,w-26,34,25,Frost),14);
            FitLine(Label(info,e.Objective,13,69,w-26,28,16,Frost),11).font=_mediumFont;
            if (h-64-infoY >= 161)
            {
                var barWidth = (w-26-27)/10f;
                for(int slot=0;slot<10;slot++)
                    Solid(info,"Chapter progress",13+slot*(barWidth+3),h-64-infoY-24,barWidth,4,
                        CoastCareer.Done(chapter*10+slot) ? Accent : slot==e.Index%10 ? Energy : BorderColor);
            }
            var tip=e.Goal switch
            {
                CoastGoal.Speed => "Slow down for turns. Speed up again to keep counting.",
                CoastGoal.Combo => "Keep each hit within 5 seconds of the last.",
                CoastGoal.Launch => $"Ramp ahead  /  Aim for {e.JumpSpeed} km/h or more",
                CoastGoal.Trick => "Hit a ramp at 35+ km/h and tap Trick in the air.",
                CoastGoal.Heat => "Smash a prop. First star in 5s, then every 12s in sight.",
                CoastGoal.Escape => "Smash a prop. Collect teal stars or hide for 5s to escape.",
                _ => chapter<5 && count<6 ? $"Clear {6-count} more to open chapter {chapter+2}" : "Credits buy cars and upgrades in Garage"
            };
            FitLine(Label(info,tip,13,99,w-26,22,13,Mist),10).font=_mediumFont;
            var ok=CoastCareer.Available(e.Index);
            HubButton(t,"Launch career",ok ? "Start mission" : $"Clear 6 missions in chapter {chapter}",0,h-53,w,53,
                ()=>_session.StartCareer(e.Index),ok).interactable=ok;
        }

        private void RewardsPage(Transform t,float w,float h)
        {
            var day=_hubDay;
            var streak=CoastDaily.Streak(day);
            FitLine(Label(t,"LOGIN STREAK    /    DAY "+streak,0,6,w,26,14,Accent),11);
            var step=(w-24)/7;
            for (int i=0;i<7;i++)
            {
                var tile=Shape(t,"Day "+(i+1),i*(step+4),37,step,51,RacingHudGraphic.Shape.Panel,
                    i+1==streak ? CoastalHudTheme.Amber : i<streak ? SelectedColor : GarageSlate);
                FitLine(Label(tile.transform,$"{200+i*50}",0,0,step,51,15,i+1==streak ? Ink : Frost,TextAnchor.MiddleCenter),10);
            }
            var claim=CoastDaily.CanClaim(day);
            HubButton(t,"Claim daily",claim ? $"Claim {CoastDaily.Prize(day)} credits" :
                _claimed>0 ? $"Claimed {_claimed} credits" : "Claimed today",0,97,w,49,()=>{
                    _claimed=CoastDaily.Claim(CoastDaily.Today);DrawHub();RefreshHome();
                },claim).interactable=claim;
            FitLine(Label(t,"ONE DRIVE    /    +200 CREDITS EACH",0,160,w,27,14,Accent),11);
            var rh=(h-221)/3;
            for(int i=0;i<3;i++)
            {
                int slot=i;
                var goal=CoastDaily.Task(day,slot);
                int best=CoastDaily.Progress(day,i);
                bool done=best>=goal.Target;
                var button=HubButton(t,"Challenge "+i,"",0,191+i*rh,w,rh-6,()=>{
                    if (slot==0) StartDaily(); else _session.StartDailyChallenge(slot);
                });
                FitLine(Label(button.transform,(i==0 ? "Finish today's race" : goal.Objective),12,0,w-107,rh-6,16,Frost),11);
                FitLine(Label(button.transform,done ? "Paid" : $"{best}/{goal.Target}  >",w-96,0,83,rh-6,14,
                    done ? Accent : CoastalHudTheme.Amber,TextAnchor.MiddleRight),10);
            }
            FitLine(Label(t,"Paid at the end of a drive   /   Resets at midnight UTC",0,h-26,w,24,13,Mist,TextAnchor.MiddleCenter),10);
        }

        public void DuelFailed()
        {
            _notice="No connection. Check Wi-Fi, address and code.";
            DrawHub();
        }
        private void DuelPage(Transform t,float w,float h)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Label(t,"Wi-Fi races are available in the installed game.",0,70,w,90,18,Frost);
#else
            var duel=_session.Duel;
            if (duel!=null)
            {
                FitLine(Label(t,duel.Host ? "Waiting for a driver" : "Connecting…",0,32,w,47,27,Accent),16);
                FitLine(Label(t,duel.Host ? "Ask the other driver to join with" : "Joining",0,95,w,32,17,Mist),12);
                FitLine(Label(t,_address,0,139,w,45,32,Frost),16);
                FitLine(Label(t,"Race code     "+duel.Pin,0,197,w,48,27,CoastalHudTheme.Amber),14);
                Label(t,"Both cars launch automatically after a countdown.",0,260,w,55,15,Mist);
                HubButton(t,"Cancel connection","Cancel",0,h-52,w,52,()=>{_session.LeaveDuel();DrawHub();});
                return;
            }
            if (_joining)
            {
                _addressDisplay=FitLine(Label(t,"",0,1,w,46,24,Frost,TextAnchor.MiddleCenter),13);
                RefreshEntry();
                FitLine(Label(t,_notice!="" ? _notice : _enterPin ? "Enter the host's four-digit code" : "Enter the host's Wi-Fi address",
                    0,44,w,28,14,Accent,TextAnchor.MiddleCenter),11);
                var keys=new[]{"1","2","3","4","5","6","7","8","9",".","0","<"};
                var keyW=(w-12)/3;
                var keyH=(h-140)/4;
                for(int i=0;i<12;i++)
                {
                    string key=keys[i];
                    HubButton(t,"Wi-Fi key "+key,key,(keyW+6)*(i%3),76+keyH*(i/3),keyW,keyH-6,()=>{
                        var input=_enterPin ? _pin : _address;
                        if(key=="<") input=input.Length==0 ? "" : input.Substring(0,input.Length-1);
                        else if (input.Length<(_enterPin ? 4 : 15) && (key!="." || !_enterPin)) input+=key;
                        if(_enterPin) _pin=input; else _address=input;
                        RefreshEntry();
                    });
                }
                HubButton(t,"Edit connection","Back",0,h-54,keyW,54,()=>{
                    if(_enterPin)_enterPin=false;else _joining=false;
                    _notice="";DrawHub();
                });
                HubButton(t,"Join now",_enterPin ? "Join race" : "Next",keyW+7,h-54,w-keyW-7,54,()=>{
                    if(_enterPin)
                    {
                        int.TryParse(_pin,out int code);
                        _notice=_session.ConnectDuel(_address,code,_route);
                    }
                    else if(System.Net.IPAddress.TryParse(_address,out var ip) && CoastDuel.Local(ip) && _address==ip.ToString())
                    { _enterPin=true; _notice=""; }
                    else _notice="Use a private address like 192.168.1.10";
                    DrawHub();
                },true);
                return;
            }
            FitLine(Label(t,"TWO PLAYERS   /   SAME WI-FI",0,12,w,32,16,Accent),12);
            Label(t,"Choose a car in the garage. One driver hosts and shares a code. The other joins on the same network.",
                0,51,w,78,15,Frost);
            FitLine(Label(t,"HOST ROUTE",0,140,w,26,13,Mist),10);
            HubButton(t,"Previous route","<",0,172,46,46,()=>{_route=(_route+3)%4;DrawHub();});
            HubButton(t,"Next route",">",w-46,172,46,46,()=>{_route=(_route+1)%4;DrawHub();});
            FitLine(Label(t,TimeTrialCareer.Levels[_route].Name,52,170,w-104,48,22,Frost,TextAnchor.MiddleCenter),12);
            FitLine(Label(t,_notice!="" ? _notice : "Non-contact race   /   The clock runs during pauses",
                0,230,w,32,14,CoastalHudTheme.Amber),10);
            HubButton(t,"Host LAN race","Host race",0,h-112,w,51,()=>{
                _address=CoastDuel.Address();
                if(_address=="") _address="Host device Wi-Fi IP";
                _notice=_session.ConnectDuel(null,UnityEngine.Random.Range(1000,10000),_route);
                DrawHub();
            },true);
            HubButton(t,"Join LAN race","Join a friend",0,h-53,w,51,()=>{
                _joining=true; _enterPin=false; _address=""; _pin=""; _notice=""; DrawHub();
            });
#endif
        }
        private void RefreshEntry() => SetText(_addressDisplay,_enterPin ? _pin.PadRight(4,'_') :
            _address.Length==0 ? "Wi-Fi address" : _address);
    }
}

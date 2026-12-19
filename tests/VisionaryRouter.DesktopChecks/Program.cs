using System.Reflection;
using System.Diagnostics;
using System.Windows.Controls;
using VisionaryRouter.Desktop;
class Check {
 [STAThread] static void Main(){var w=new RouterWindow();var t=w.GetType();const BindingFlags f=BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly;void Set(string n,object v)=>t.GetField(n,f)!.SetValue(w,v);T Get<T>(string n)=>(T)t.GetField(n,f)!.GetValue(w)!;void Render()=>t.GetMethod("Render",f)!.Invoke(w,null);void Assert(bool ok,string msg){if(!ok)throw new Exception(msg);Console.WriteLine("PASS "+msg);}
 var records=Enumerable.Range(0,10000).Select(i=>new Device{Id=Guid.NewGuid(),Name="Device "+i,IpAddress="10.0."+(i/255)+"."+(i%255),Type=i%2==0?"Encoder":"Decoder",Enabled=true,SortOrder=i}).ToList();Set("devices",records);Set("connected",true);var sw=Stopwatch.StartNew();Render();sw.Stop();Assert(Get<StackPanel>("sources").Children.Count==12&&Get<Panel>("destinations").Children.Count==12,"10,000 devices produce only 24 routing cards");Console.WriteLine("Render milliseconds: "+sw.ElapsedMilliseconds);Set("page",400);Render();Assert(Get<StackPanel>("sources").Children.Count<=12,"bounded cards on later pages");Set("source",records[0].Id);Get<HashSet<Guid>>("selected").Add(records[1].Id);Set("query","Device 9999");Set("page",0);Render();Assert(Get<Panel>("destinations").Children.Count==1,"search finds a device beyond the first page");Assert(Get<Guid?>("source")==records[0].Id&&Get<HashSet<Guid>>("selected").Contains(records[1].Id),"search preserves routing selections");Set("query","");Set("connected",false);Render();Assert(!Get<Button>("route").IsEnabled,"routing disabled when disconnected");Set("connected",true);records[0].ColorIndex=0;records[1].OnlineState="Online";records[1].CurrentEncoderIp=records[0].IpAddress;
 Set("presets",new List<Preset>{new(){Id=Guid.NewGuid(),Name="Show",Active=true,Routes=[new(){EncoderId=records[0].Id,DecoderId=records[1].Id}]},new(){Id=Guid.NewGuid(),Name="Gone",Routes=[new(){EncoderId=Guid.NewGuid(),DecoderId=records[1].Id}]}});Render();
 List<Button> Quick()=>Get<WrapPanel>("presetBar").Children.OfType<Button>().Where(b=>b.Tag is Guid).ToList();string NameOf(Button b)=>System.Windows.Automation.AutomationProperties.GetName(b);
 Assert(Quick().Count==2&&Quick()[0].IsEnabled&&NameOf(Quick()[0]).EndsWith(", live"),"a preset is a button on the Route page and says when it is live");
 Assert(!Quick()[1].IsEnabled,"a preset whose source was removed cannot be pressed");
 Set("source",null!);Get<HashSet<Guid>>("selected").Clear();records[1].RoutedSourceColorIndex=0;records[2].ColorIndex=1;records[5].OnlineState="Online";records[5].CurrentEncoderIp=records[2].IpAddress;records[5].RoutedSourceColorIndex=1;Render();
 string Edge(string panel,int i)=>((Button)Get<Panel>(panel).Children[i]).BorderBrush.ToString();
 Assert(Edge("sources",0)==Edge("destinations",0)&&Edge("sources",1)==Edge("destinations",2)&&Edge("sources",0)!=Edge("sources",1)&&Edge("sources",2)==Edge("destinations",1)&&Edge("sources",2)!=Edge("sources",0),"a source and the destinations following it share a highlight, and each source has its own");
 Guid a=Guid.NewGuid(),b=Guid.NewGuid(),c=Guid.NewGuid();
 Assert(RouterWindow.Moved([a,b,c],a,c).SequenceEqual([b,c,a])&&RouterWindow.Moved([a,b,c],c,a).SequenceEqual([c,a,b])&&RouterWindow.Moved([a,b,c],b,b).SequenceEqual([a,b,c]),"moving an item puts it in the place it was dropped on");
 Assert(RouterWindow.Merged([a,b,c],[c,a]).SequenceEqual([c,b,a]),"rearranging some cards leaves the hidden ones in place");
 var single=Source(true);single.Inputs=["HDMI1"];
 Assert(!single.HasInputSwitch&&single.LightFor("HDMI1") is ("Good",_,true),"an encoder with one input shows a live light and no switch");
 Set("connected",false);Render();Assert(Quick().All(b=>!b.IsEnabled),"preset buttons are off while disconnected");w.Close();
 Device Source(bool? signal,string state="Online")=>new(){Type="Encoder",OnlineState=state,VideoSignalPresent=signal,VideoTiming=signal==true?"3840×2160 30Hz":null};
 Assert(Source(true).SignalLight is ("Good","signal detected, 3840×2160 30Hz")&&Source(false).SignalLight is ("Warn","no signal"),"input light is green with a signal and amber without");
 Assert(Source(null).SignalLight?.Brush=="Faint"&&Source(true,"Offline").SignalLight==null&&new Device{Type="Decoder",OnlineState="Online",VideoSignalPresent=true}.SignalLight==null,"input light is grey while unknown, and absent when offline or on a decoder");
 var inputs=Source(true);inputs.VideoInput="HDMI1";inputs.OtherInputs=[new(){Input="HDMI2",Present=true,CheckedUtc=DateTime.UtcNow}];
 Assert(inputs.LightFor("HDMI1") is ("Good",_,true)&&inputs.LightFor("HDMI2") is ("Good",_,false)&&inputs.LightFor("USB-C") is ("Faint",_,false),"every input has a light, and only the selected one is live");
 }
}

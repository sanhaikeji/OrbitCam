using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using System.Globalization;
using System.Threading;

sealed partial class Desktop : Window
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name,int n);
    [StructLayout(LayoutKind.Sequential)] struct Bounds {public int x,y,r,b;}
    static readonly string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrbitCam-Desk");
    static readonly string prefs=Path.Combine(dir,"position.txt");
    static readonly Brush ink=Paint("#F5F6F8"), dim=Paint("#AFB5BF"), accent=Paint("#FF594E"),
        baseColor=Paint("#FA191B20"), border=Paint("#41434A"), tile=Paint("#2D3037");
    static Brush Paint(string value) {return (Brush)new BrushConverter().ConvertFromString(value);}
    BitmapSource viewL,viewR;
    readonly Image pet=new Image();
    readonly DispatcherTimer pulse=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(500)};
    readonly DispatcherTimer recall=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(20)};
    readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
    enum AvoidMode { Off, Auto }
    AvoidMode mode=AvoidMode.Auto;
    bool dodged;
    long outsideSince=-1,protectedUntil;
    Rect refuge;
    readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
    readonly Window note=Overlay("OrbitCam · 通讯"), panel=Overlay("OrbitCam · 控制台");
    readonly TextBlock speech=Label("",13,ink), clock=Label("25:00",36,ink);
    readonly TextBlock state=Label("",12,dim);
    readonly bool test;
    IntPtr hwnd;
    int size=256, preset=25, answer;
    double location=.91, startX, originX;
    bool left=true,ghost,hidden,fullscreen,dragging,paused,running,done;
    DateTime expires,until;
    TimeSpan remaining;
    Rect area;
    string lastNote;
    static Window Overlay(string name){
        return new Window{Title=name,WindowStyle=WindowStyle.None,AllowsTransparency=true,
            Background=Brushes.Transparent,ShowInTaskbar=false,Topmost=true,ShowActivated=false,
            ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,
            WindowStartupLocation=WindowStartupLocation.Manual,UseLayoutRounding=true};
    }
    static TextBlock Label(string s,double em,Brush color){
        return new TextBlock{Text=s,FontSize=em,Foreground=color,FontFamily=new FontFamily("Microsoft YaHei UI"),
            VerticalAlignment=VerticalAlignment.Center};
    }
    static Border Frame(UIElement child,int pad){
        return new Border{Background=baseColor,BorderBrush=border,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(7),Padding=new Thickness(pad),Child=child};
    }
    static IntPtr Handle(Window w){return new WindowInteropHelper(w).Handle;}
    static void Passive(Window w,bool through){
        var h=Handle(w);
        int ex=GetWindowLong(h,-20)|0x08000080;
        SetWindowLong(h,-20,through?ex|32:ex&~32);
    }
    void LoadPosition() {
        if(test || !File.Exists(prefs))return;
        try{
            string[] v=File.ReadAllLines(prefs);
            if(v.Length<4)return;
            if(v.Length>=5)mode=v[4]=="Off"?AvoidMode.Off:AvoidMode.Auto;
            if(v.Length>=6 && v[5].Length==1 && "0123".Contains(v[5]))tone=v[5][0]-'0';
            int s=int.Parse(v[0]);double p=double.Parse(v[1],CultureInfo.InvariantCulture);
            if(p>=0 && p<=1 && s>=160 && s<=480){size=s;location=p;left=v[2]=="L";preset=v[3]=="5"?5:v[3]=="50"?50:25;}
        }catch(Exception){}
    }
    void SavePosition(){
        if(test)return;
        try{
            Directory.CreateDirectory(dir);
            File.WriteAllLines(prefs,new[]{size.ToString(),location.ToString("R",CultureInfo.InvariantCulture),left?"L":"R",preset.ToString(),mode.ToString(),tone.ToString()});
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    Desktop(bool check) {
        test=check;
        Title="OrbitCam";AllowsTransparency=true;WindowStyle=WindowStyle.None;
        Background=Brushes.Transparent;ShowActivated=false;ShowInTaskbar=false;Topmost=true;
        ResizeMode=ResizeMode.NoResize;UseLayoutRounding=true;
        Content=pet;pet.Stretch=Stretch.Fill;RenderOptions.SetBitmapScalingMode(pet,BitmapScalingMode.HighQuality);
        SourceInitialized+=delegate{hwnd=Handle(this);Passive(this,false);};
        note.SourceInitialized+=delegate{Passive(note,true);};
        panel.Deactivated+=delegate{panel.Hide();};
        panel.KeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape)panel.Hide();};
        panel.Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){if(!quitting){e.Cancel=true;panel.Hide();}};
        panel.ShowActivated=true;
        var text=new StackPanel{Orientation=Orientation.Horizontal};
        var light=Label("●",10,accent);light.Margin=new Thickness(0,0,9,0);
        text.Children.Add(light);text.Children.Add(speech);note.Content=Frame(text,10);
        LoadPosition();LoadSkin();InitSight();Place();
        if(!test){
            MouseEnter+=delegate{Dodge(GetAsyncKeyState((int)Forms.Keys.ShiftKey)<0);};
            recall.Tick+=delegate{
                if(!dodged || fullscreen)return;
                var p=Forms.Cursor.Position;
                TrackRecall(elapsed.ElapsedMilliseconds,refuge.Contains(p.X,p.Y));
            };
        }
        MouseLeftButtonDown+=delegate {
            startX=Forms.Cursor.Position.X;originX=Left;dragging=false;CaptureMouse();
        };
        MouseMove+=delegate(object s,MouseEventArgs e){
            if(IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed){
                double dx=(Forms.Cursor.Position.X-startX)/PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
                if(Math.Abs(dx)>4)dragging=true;
                if(dragging){location=Math.Max(0,Math.Min(1,(originX+dx+MountOffset()-area.Left)/area.Width));Place();}
            } else Cursor=Eye(e.GetPosition(this))?Cursors.Hand:Cursors.SizeWE;
        };
        MouseLeftButtonUp+=delegate(object s,MouseButtonEventArgs e){
            if(!IsMouseCaptured)return;ReleaseMouseCapture();
            if(dragging){SavePosition();return;}
            Press(e.GetPosition(this));
        };
        MouseRightButtonUp+=delegate{OpenPanel();};
        MouseWheel+=delegate(object s,MouseWheelEventArgs e){ResizePet(Math.Sign(e.Delta)*16);e.Handled=true;};
        Closed+=delegate{Quit();};
        if(!test) {
            Tray();
            pulse.Tick+=delegate{Tick();};pulse.Start();
        }
    }
    void Dodge(bool shift){
        if(shift || mode==AvoidMode.Off || ghost || hidden || fullscreen || dodged || !IsVisible ||
           panel.IsVisible || IsMouseCaptured || elapsed.ElapsedMilliseconds<protectedUntil)return;
        // Use screen pixels because the WPF window is hidden during the wait.
        refuge=new Rect(PointToScreen(new Point()),PointToScreen(new Point(Width,Height)));
        if(sight.IsVisible)refuge.Union(new Rect(sight.PointToScreen(new Point()),sight.PointToScreen(new Point(sight.ActualWidth,sight.ActualHeight))));
        refuge.Inflate(8,8);
        dodged=true;
        outsideSince=-1;
        Hide();Refresh();
        if(!test)recall.Start();
    }
    void TrackRecall(long now,bool inside){
        if(!dodged || fullscreen)return;
        if(inside)outsideSince=-1;
        else if(outsideSince<0)outsideSince=now;
        else if(now-outsideSince>=700){
            CancelDodge();Place();Show();Refresh();
        }
    }
    void CancelDodge(){
        recall.Stop();dodged=false;
    }
    void ChooseMode(AvoidMode next){
        mode=next;SavePosition();
        if(dodged && mode==AvoidMode.Off)VisiblePet(true);
        if(ghost && mode!=AvoidMode.Off)SetGhost(false);
        Refresh();
    }
    bool Eye(Point p) {
        double x=Width*(custom?.5:left?.34:.66),y=Height*LensY;
        return (p-new Point(x,y)).Length<=Math.Max(14,Height*.073);
    }
    void Press(Point p){
        if(!Eye(p)){left=!left;Place();SavePosition();return;}
        if(running){Say((paused?"已暂停  ":"专注剩余  ")+TimeText());return;}
        if(done){done=false;Say("本次专注已完成。休息一下吧。");return;}
        string[] lines={DateTime.Now.ToString("HH:mm")+"  ·  我在。","正在值守。你可以放心忙了。","第 3 次接触。镜头依然完好。","我看见了一根手指。","人类偶尔也需要待机。","建议补充 200 毫升水。"};
        Say(lines[answer++%lines.Length]);
    }
    void ResizePet(int delta){size=Math.Max(160,Math.Min(480,size+delta));Place();SavePosition();Say(size+"  px");}
    // The rotation joint sits at different x coordinates in the two art plates.
    double MountOffset(){return Width*.5;}
    void Place(){
        area=SystemParameters.WorkArea;
        var pic=left?viewL:viewR;pet.Source=pic;
        Height=Math.Min(Math.Min(size,area.Height-55),area.Width*pic.PixelHeight/pic.PixelWidth);Width=Height*pic.PixelWidth/pic.PixelHeight;
        double anchor=Math.Max(area.Left+Width/2,Math.Min(area.Right-Width/2,area.Left+location*area.Width));
        Left=anchor-MountOffset();
        Top=area.Top;
        if(note.IsVisible)Dock(note);
        if(panel.IsVisible)Dock(panel);
        Project();
    }
    void Dock(Window w){
        w.ContentRendered-=OnRender;w.ContentRendered+=OnRender;
        var body=(FrameworkElement)w.Content;
        body.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        double width=body.DesiredSize.Width, height=body.DesiredSize.Height;
        double x=Left+(Width-width)/2,y=Top+Height+7;
        if(y+height>area.Bottom){x=Left>area.Left+area.Width/2?Left-width-10:Left+Width+10;y=Top+12;}
        w.Left=Math.Max(area.Left+5,Math.Min(area.Right-width-5,x));w.Top=y;
    }
    void OnRender(object sender,EventArgs e){Dock((Window)sender);}
    void Say(string msg){
        lastNote=msg;until=DateTime.UtcNow.AddSeconds(3.2);Refresh();
    }
    string TimeText(){
        double sec=(paused?remaining:expires-DateTime.UtcNow).TotalSeconds;
        int s=running?(int)Math.Max(0,Math.Ceiling(sec)):(done?0:preset*60);
        return (s/60).ToString("00")+":"+(s%60).ToString("00");
    }
    void Refresh(){
        Project();
        string time=TimeText();
        clock.Text=time;state.Text=running?(paused?"已暂停":"专注中"):(done?"计时完成":"专注计时");
        var msg=DateTime.UtcNow<until?lastNote:done?"专注完成，休息一下。":running?(paused?"已暂停  ":"专注  ")+time:null;
        if(!test)tray.Text="OrbitCam  ·  "+(running?state.Text+" "+time:ghost?"鼠标穿透":hidden?"已隐藏":dodged?"避让中":"值守");
        if(msg==null || hidden || dodged || fullscreen || panel.IsVisible){if(note.IsVisible)note.Hide();return;}
        if(speech.Text!=msg || !note.IsVisible){speech.Text=msg;Dock(note);if(!note.IsVisible)note.Show();}
    }
    void ToggleTimer(){
        if(!running){done=false;paused=false;running=true;expires=DateTime.UtcNow.AddMinutes(preset);}
        else if(paused){expires=DateTime.UtcNow+remaining;paused=false;}
        else {remaining=expires-DateTime.UtcNow;paused=true;}
        until=DateTime.MinValue;BuildPanel();Refresh();
    }
    void ResetTimer(){running=done=paused=false;until=DateTime.MinValue;BuildPanel();Refresh();}

    Button Btn(string caption,Action action,bool active=false,string tip=null){
        var button=new Button{Content=caption,Foreground=active?Brushes.White:ink,
            Background=active?Paint("#BA322C"):tile,BorderThickness=new Thickness(0),
            FontSize=13,Cursor=Cursors.Hand,Height=32,Margin=new Thickness(2),ToolTip=tip,
            FontFamily=new FontFamily(tip==null?"Microsoft YaHei UI":"Segoe MDL2 Assets")};
        var template=new ControlTemplate(typeof(Button));
        var shell=new FrameworkElementFactory(typeof(Border));
        shell.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
        shell.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        shell.AppendChild(content);template.VisualTree=shell;button.Template=template;
        button.MouseEnter+=delegate{button.Background=active?Paint("#DB4034"):border;};
        button.MouseLeave+=delegate{button.Background=active?Paint("#BA322C"):tile;};
        button.Click+=delegate{action();};return button;
    }
    static UIElement Row(params Button[] buttons){
        var row=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};
        foreach(var b in buttons)row.Children.Add(b);return row;
    }
    void BuildPanel(){
        foreach(var label in new[]{state,clock}){
            var parent=label.Parent as Panel;
            if(parent!=null)parent.Children.Remove(label);
        }
        var body=new StackPanel{Width=226};
        var head=new DockPanel();
        var close=Btn("\uE711",()=>panel.Hide(),false,"关闭控制台");
        close.Width=32;DockPanel.SetDock(close,System.Windows.Controls.Dock.Right);head.Children.Add(close);
        var title=Label("OrbitCam",16,ink);title.FontWeight=FontWeights.Bold;
        title.Margin=new Thickness(3,0,12,0);head.Children.Add(title);head.Children.Add(state);
        body.Children.Add(head);
        clock.FontFamily=new FontFamily("Consolas");clock.Margin=new Thickness(2,8,0,8);
        clock.HorizontalAlignment=HorizontalAlignment.Center;body.Children.Add(clock);
        if(!running){
            var choices=new Button[3];int i=0;
            foreach(int m in new[]{5,25,50}){
                int minutes=m;
                choices[i++]=Btn(m+" 分钟",()=>{preset=minutes;ResetTimer();SavePosition();},m==preset);
            }
            body.Children.Add(Row(choices));
        }
        var run=Btn(!running?"开始专注":paused?"继续":"暂停",ToggleTimer,running);
        body.Children.Add(running?Row(run,Btn("结束",ResetTimer)):Row(run));
        body.Children.Add(new Border{Height=1,Background=border,Margin=new Thickness(2,12,2,12)});
        body.Children.Add(Row(Btn("\uE76B",()=>{location=0;left=false;Adjust();},false,"移到左侧"),
            Btn("\uE76C",()=>{location=1;left=true;Adjust();},false,"移到右侧"),
            Btn("\uE738",()=>ResizePet(-16),false,"缩小"),
            Btn("\uE710",()=>ResizePet(16),false,"放大")));
        body.Children.Add(Row(Btn(ghost?"恢复点击":"鼠标穿透",()=>SetGhost(!ghost)),Btn("隐藏",()=>VisiblePet(false)),Btn("退出",Quit)));
        state.Text=running?(paused?"已暂停":"专注中"):(done?"已完成":"专注计时");clock.Text=TimeText();
        panel.Content=Frame(body,12);Dock(panel);
    }
    void Adjust(){Place();SavePosition();}
    void OpenPanel(){
        if(panel.IsVisible){panel.Hide();return;}
        if(hidden || dodged)VisiblePet(true);
        note.Hide();sight.Hide();BuildPanel();panel.Show();panel.Activate();
    }
    void SetGhost(bool value){
        if(dodged)VisiblePet(true);
        ghost=value;panel.Hide();Passive(this,value);Say(ghost?"已穿透，双击托盘图标恢复。":"已恢复点击。");
    }
    void VisiblePet(bool show){
        CancelDodge();
        hidden=!show;panel.Hide();
        if(show){
            protectedUntil=elapsed.ElapsedMilliseconds+5000;
            fullscreen=!test && IsFull();
            Place();if(!fullscreen)Show();
        }else Hide();
        Refresh();
    }
    void Tray(){
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        var menu=new Forms.ContextMenuStrip();
        var show=menu.Items.Add("显示",null,delegate{VisiblePet(true);SetGhost(false);});
        menu.Items.Add("控制台",null,delegate{OpenPanel();});
        SightMenu(menu);SkinMenu(menu);
        var modes=new Forms.ToolStripMenuItem("鼠标避让");
        menu.Items.Add(modes);
        string[] labels={"关闭避让","移开后自动回来"};
        foreach(AvoidMode option in Enum.GetValues(typeof(AvoidMode))){
            AvoidMode choice=option;
            modes.DropDownItems.Add(labels[(int)choice],null,delegate{ChooseMode(choice);});
        }
        modes.DropDownOpening+=delegate{
            for(int i=0;i<labels.Length;i++)((Forms.ToolStripMenuItem)modes.DropDownItems[i]).Checked=i==(int)mode;
        };
        var through=menu.Items.Add("鼠标穿透",null,delegate{SetGhost(!ghost);});
        var hide=menu.Items.Add("隐藏",null,delegate{VisiblePet(false);});
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 OrbitCam",null,delegate{Quit();});
        menu.Opening+=delegate{show.Text=ghost?"恢复点击":"显示";through.Text=ghost?"关闭鼠标穿透":"鼠标穿透";hide.Enabled=!hidden;};
        tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate{VisiblePet(true);SetGhost(false);};
        tray.Text="OrbitCam";tray.Visible=true;
    }
    bool IsFull(){
        IntPtr h=GetForegroundWindow();Bounds rect;
        if(h==IntPtr.Zero || h==hwnd || h==GetShellWindow() || h==Handle(panel) || !GetWindowRect(h,out rect))return false;
        var b=Forms.Screen.PrimaryScreen.Bounds;
        if(rect.x>b.X || rect.y>b.Y || rect.r<b.Right || rect.b<b.Bottom)return false;
        var name=new System.Text.StringBuilder(128);GetClassName(h,name,128);
        return name.ToString()!="WorkerW" && name.ToString()!="Progman" && name.ToString()!="Shell_TrayWnd";
    }
    void Tick(){
        if(running && !paused && DateTime.UtcNow>=expires){
            running=false;done=true;until=DateTime.MinValue;
            if(panel.IsVisible)BuildPanel();
            if(!test && !fullscreen)tray.ShowBalloonTip(4000,"OrbitCam","专注结束。请休息片刻。",Forms.ToolTipIcon.Info);
        }
        if(!hidden && !test){
            bool full=IsFull();
            if(full!=fullscreen){
                fullscreen=full;
                if(full){panel.Hide();Hide();recall.Stop();}
                else if(dodged){outsideSince=-1;recall.Start();}
                else Show();
            }
            if(area!=SystemParameters.WorkArea)Place();
        }
        Refresh();
    }
    bool quitting;
    void Quit(){
        if(quitting)return;quitting=true;
        contrast.Stop();
        if(readout.Frame!=null)readout.Frame.Dispose();
        feed.Dispose();pulse.Stop();recall.Stop();SavePosition();tray.Visible=false;tray.Dispose();Application.Current.Shutdown();
    }
    static void Verify(bool condition,string message){
        if(!condition)throw new Exception(message);
    }
    static void Snapshot(FrameworkElement item,string path){
        item.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)Math.Ceiling(item.ActualWidth*2),(int)Math.Ceiling(item.ActualHeight*2),192,192,PixelFormats.Pbgra32);
        bmp.Render(item);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Create(path))encoder.Save(stream);
    }
    void CheckSight(string folder){
        var now=DateTime.UtcNow;
        var u=new Usage();
        Action<int,string> record=(age,payload)=>u.Read("{\"type\":\"event_msg\",\"timestamp\":\""+now.AddSeconds(-age).ToString("o")+"\",\"payload\":"+payload+"}");
        record(20,"{\"type\":\"task_started\"}");
        record(10,"{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"total_tokens\":2000,\"output_tokens\":420},\"last_token_usage\":{\"total_tokens\":2000,\"output_tokens\":420}}}");
        Verify(u.Left[0]==-1 && u.Speed==42,"initial");
        string sample="{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"total_tokens\":6280,\"output_tokens\":1284}},\"rate_limits\":{\"primary\":{\"window_minutes\":300,\"used_percent\":18},\"secondary\":{\"window_minutes\":10080,\"used_percent\":33}}}";
        record(0,sample);record(0,sample);
        Verify(u.Minute(now)==6280 && u.Minute(now.AddSeconds(61))==0 && u.Speed==86.4 && u.Left[0]==82 && u.Left[1]==67,"metrics");
        record(0,"{\"type\":\"agent_message\"}");
        feed.Current=u;size=256;location=.5;left=true;tone=2;Place();
        Verify(sight.IsVisible && sight.Left<Left,"left projection");
        Snapshot(readout,Path.Combine(folder,"left.png"));
        Snapshot(pet,Path.Combine(folder,"L.png"));
        tone=0;Project();readout.UpdateLayout();
        readout.Frame.CheckSplit(folder);
        left=false;tone=1;Place();
        Verify(sight.Left>Left,"right projection");
        Snapshot(readout,Path.Combine(folder,"right.png"));
        Snapshot(pet,Path.Combine(folder,"R.png"));
        expanded=true;location=1;Place();
        Verify(sight.Left<Left && readout.Height==201,"edge");
        Snapshot(readout,Path.Combine(folder,"detail.png"));
        ChooseMode(AvoidMode.Auto);Dodge(false);Verify(!sight.IsVisible,"dodge projection");
        TrackRecall(0,false);TrackRecall(701,false);Verify(sight.IsVisible,"restore projection");
        record(0,"{\"type\":\"task_complete\"}");
        Verify(u.Active(now.AddSeconds(4))&&!u.Active(now.AddSeconds(5)),"expiry");
        u.Last=now.AddSeconds(-6);Project();Verify(!sight.IsVisible,"idle");
        using(var live=new SessionFeed()){
            live.Start();
            for(int i=0;i<30&&live.Current.Total<0;i++)Thread.Sleep(100);
            var v=live.Current;
            File.WriteAllText(Path.Combine(folder,"live.txt"),"active="+v.Active(DateTime.UtcNow)+" phase="+v.Phase+" sample="+v.Sample.ToString("o")+" speed="+v.Speed+" minute="+v.Minute(DateTime.UtcNow));
            feed.Current=v;tone=0;Project();
            if(sight.IsVisible)Snapshot(readout,Path.Combine(folder,"live.png"));
        }
    }
    void Check(string folder){
        Show();UpdateLayout();
        Snapshot(pet,Path.Combine(folder,"pet.png"));
        Press(new Point(Width*.34,Height*LensY));Verify(note.IsVisible && left,"lens");
        double anchor=Left+MountOffset();
        Press(new Point(Width*.5,Height*.7));Verify(!left && pet.Source==viewR,"side");
        Verify(Math.Abs(anchor-Left-MountOffset())<1,"mount");
        Press(new Point(Width*.66,Height*LensY));Verify(!left && answer==2,"lens R");
        ResizePet(600);Verify(size==480,"max");ResizePet(-700);Verify(size==160,"min");
        SetGhost(true);Verify((GetWindowLong(hwnd,-20)&32)!=0,"pass");
        SetGhost(false);Verify((GetWindowLong(hwnd,-20)&32)==0,"restore");
        OpenPanel();panel.UpdateLayout();Snapshot((FrameworkElement)panel.Content,Path.Combine(folder,"panel.png"));
        ToggleTimer();Verify(TimeText()=="25:00","start");ToggleTimer();Verify(paused,"pause");
        ToggleTimer();expires=DateTime.UtcNow.AddSeconds(-1);Tick();Verify(!running&&done,"finish");
        ResetTimer();Verify(!done && !running,"reset");
        VisiblePet(false);Verify(!IsVisible && !note.IsVisible,"hidden");VisiblePet(true);
        protectedUntil=0;
        Dodge(true);Verify(IsVisible,"shift bypass");
        Dodge(false);Verify(!IsVisible && !note.IsVisible && dodged,"hide on contact");
        TrackRecall(0,false);TrackRecall(680,true);TrackRecall(700,false);
        TrackRecall(1399,false);Verify(!IsVisible,"re-entry resets delay");
        TrackRecall(1400,false);Verify(IsVisible && !dodged,"timed return");
        Dodge(false);VisiblePet(true);
        Dodge(false);Verify(IsVisible,"recall grace");
        protectedUntil=0;Dodge(false);VisiblePet(false);
        TrackRecall(1700,true);Verify(!dodged && hidden && !IsVisible,"manual hide wins");
        VisiblePet(true);protectedUntil=0;ChooseMode(AvoidMode.Off);Dodge(false);
        Verify(IsVisible,"off");
        CheckSight(folder);
        string l=Path.Combine(folder,"L.png"),r=Path.Combine(folder,"R.png");
        SetSkin(new[]{l});Verify(custom && viewR is TransformedBitmap,"mirror");
        SetSkin(new[]{l,r});Verify(custom && !(viewR is TransformedBitmap),"pair");
        SetSkin(null);Verify(!custom,"default");
        File.WriteAllText(Path.Combine(folder,"result.txt"),"PASS: views, lens, resize, pass-through, panel, focus, hide, Shift, auto, re-entry, manual, off.");
        Quit();
    }
    [STAThread] public static int Main(string[] args){
        bool check=args.Length==2 && args[0]=="--check";
        bool first;
        using(var once=new Mutex(true,check?null:@"Local\DeskOrbitCam_Optics_v2",out first)){
            if(!first && !check)return 0;
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var w=new Desktop(check);
                if(check){w.Check(args[1]);return 0;}
                w.Show();w.Say("OrbitCam 已就位。");app.Run();return 0;
            }catch(Exception ex){
                string folder=check?args[1]:dir;
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder,"error.txt"),ex.ToString());
                return 1;
            }
        }
    }
}

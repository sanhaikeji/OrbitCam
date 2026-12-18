using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing=System.Drawing;
using Forms=System.Windows.Forms;

sealed partial class Desktop {
    readonly SessionFeed feed=new SessionFeed();
    readonly Window sight=Overlay("OrbitCam · Codex");
    readonly Readout readout=new Readout();
    int tone;
    bool expanded;
    readonly DispatcherTimer contrast=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
    void InitSight(){
        sight.Content=readout;
        contrast.Tick+=delegate{SampleBackground();};
        sight.IsVisibleChanged+=delegate{if(!sight.IsVisible)contrast.Stop();};
        sight.SourceInitialized+=delegate{Passive(sight,ghost);};
        if(test)return;
        sight.MouseEnter+=delegate{Dodge(GetAsyncKeyState(16)<0);};
        sight.MouseLeftButtonUp+=delegate{
            if(GetAsyncKeyState(16)<0){expanded=!expanded;Project();}
        };
        feed.Start();
    }
    void SightMenu(Forms.ContextMenuStrip menu){
        var options=new Forms.ToolStripMenuItem("Codex 视线投影");
        menu.Items.Add(options);
        foreach(string name in new[]{"自动字色","浅色字","深色字","关闭投影"}){
            int index=options.DropDownItems.Count;
            options.DropDownItems.Add(name,null,delegate{tone=index;SavePosition();Project();});
        }
        options.DropDownOpening+=delegate{
            for(int i=0;i<4;i++)((Forms.ToolStripMenuItem)options.DropDownItems[i]).Checked=i==tone;
        };
    }
    void SampleBackground(){
        if(tone!=0 || !sight.IsVisible || readout.Frame==null)return;
        var origin=readout.PointToScreen(new Point());
        readout.Frame.Sample((int)Math.Round(origin.X),(int)Math.Round(origin.Y));
    }
    void Project(){
        var now=DateTime.UtcNow;
        var data=feed.Current;
        if(!data.Active(now)||tone==3){expanded=false;if(sight.IsVisible)sight.Hide();return;}
        if(!IsVisible||hidden||dodged||fullscreen||panel.IsVisible){if(sight.IsVisible)sight.Hide();return;}
        double a=Left-area.Left,b=area.Right-Left-Width;
        double s=Math.Max(1,Math.Min(1.45,Height/256));
        bool before=(left?a:b)>=236*s?left:a>=b;
        s=Math.Min(s,Math.Max(a,b)/236);
        if(s<=0)return;
        double inset=custom?0:Width*.025;
        double x=before?Left-236*s+inset:Left+Width-inset;
        double y=Top+Height*LensY-52*s;
        readout.Width=236*s;readout.Height=(expanded?201:140)*s;
        readout.Before=before;readout.Light=tone==1;readout.Auto=tone==0;
        readout.Data=data;readout.Now=now;readout.Scale=s;readout.More=expanded;
        readout.InvalidateVisual();
        sight.Left=x;sight.Top=y;
        if(!sight.IsVisible)sight.Show();
        contrast.IsEnabled=tone==0 && !test;
        if(tone==0){sight.UpdateLayout();SampleBackground();}
        if(((GetWindowLong(Handle(sight),-20)&32)!=0)!=ghost)Passive(sight,ghost);
    }
    sealed class ContrastFrame:IDisposable {
        public readonly int W,H;
        public readonly double Dpi;
        public readonly WriteableBitmap Image;
        readonly Drawing.Bitmap capture;
        readonly Drawing.Graphics graphics;
        readonly int[] background,output,sum,count;
        readonly int[][] layers;
        readonly bool[] white;
        readonly byte[] edges;
        readonly RenderTargetBitmap target;
        public ContrastFrame(int w,int h,double dpi){
            W=w;H=h;Dpi=dpi;
            Image=new WriteableBitmap(w,h,96*dpi,96*dpi,PixelFormats.Pbgra32,null);
            target=new RenderTargetBitmap(w,h,96*dpi,96*dpi,PixelFormats.Pbgra32);
            capture=new Drawing.Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            graphics=Drawing.Graphics.FromImage(capture);
            background=new int[w*h];output=new int[w*h];white=new bool[w*h];
            edges=new byte[w*h];
            layers=new[]{new int[w*h],new int[w*h]};
            sum=new int[(w+1)*(h+1)];count=new int[sum.Length];
        }
        public void Dispose(){graphics.Dispose();capture.Dispose();}
        public void Cache(Visual visual,int index){
            target.Clear();target.Render(visual);target.CopyPixels(layers[index],W*4,0);
        }
        public void CheckSplit(string folder){
            int split=(int)(16*Dpi);
            double[] dx={1,0,1,1,.4,1},dy={0,1,1,-1,1,-.35};
            for(int pass=0;pass<dx.Length;pass++){
                int wrong=0,soft=0;
                for(int i=0;i<background.Length;i++)
                    background[i]=(i%W-split)*dx[pass]+(i/W-51*Dpi)*dy[pass]<0?0x232629:0xf2f4f5;
                Update(false);
                int dark=0,light=0;
                var preview=new int[output.Length];
                for(int k=0;k<output.Length;k++){
                    int alpha=(int)((uint)output[k]>>24);
                    int x=k%W,y=k/W;
                    if(alpha>230 && x>=4*Dpi && x<27*Dpi && y>30*Dpi && y<70*Dpi){
                        double distance=(x-split)*dx[pass]+(y-51*Dpi)*dy[pass];
                        double offset=Math.Abs(distance)/Math.Sqrt(dx[pass]*dx[pass]+dy[pass]*dy[pass]);
                        if(offset>1.0 && white[k]!=(distance<0))wrong++;
                        if(offset<=1.0 && output[k]!=layers[0][k] && output[k]!=layers[1][k])soft++;
                        if(distance < -4*Dpi && (output[k]&255)>180)light++;
                        if(distance > 4*Dpi && (output[k]&255)<90)dark++;
                    }
                    int c=output[k];
                    for(int shift=0;shift<24;shift+=8)c+=(((background[k]>>shift)&255)*(255-alpha)/255)<<shift;
                    preview[k]=c|unchecked((int)0xff000000);
                }
                Verify(light>0 && dark>0 && wrong==0 && soft>0,"split glyph "+pass+" errors "+wrong+" blended "+soft);
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(W,H,96,96,PixelFormats.Bgra32,null,preview,W*4)));
                using(var stream=System.IO.File.Create(System.IO.Path.Combine(folder,"split"+pass+".png")))png.Save(stream);
            }
        }
        public void Sample(int x,int y){
            try{
                graphics.CopyFromScreen(x,y,0,0,capture.Size,Drawing.CopyPixelOperation.SourceCopy);
                var bits=capture.LockBits(new Drawing.Rectangle(0,0,W,H),System.Drawing.Imaging.ImageLockMode.ReadOnly,capture.PixelFormat);
                try{Marshal.Copy(bits.Scan0,background,0,background.Length);}
                finally{capture.UnlockBits(bits);}
                Update(false);
            }catch(System.ComponentModel.Win32Exception){}
            catch(ExternalException){}
        }
        public void Update(bool force){
            int pitch=W+1;
            // Ignore our own strokes. Summed areas let us look past thick glyphs.
            for(int y=0,k=0;y<H;y++){
                int value=0,n=0;
                for(int x=0;x<W;x++,k++){
                    int c=background[k];
                    edges[k]=0;
                    if((layers[0][k] & unchecked((int)0xff000000))==0){
                        int v=Luma(c);
                        value+=v;
                        if(x>0 && layers[0][k-1]==0)edges[k]=Crossing(Luma(background[k-1]),v);
                        if(y>0 && layers[0][k-W]==0)edges[k]|=(byte)(Crossing(Luma(background[k-W]),v)<<2);
                        n++;
                    }
                    int j=(y+1)*pitch+x+1;
                    sum[j]=sum[j-pitch]+value;
                    count[j]=count[j-pitch]+n;
                }
            }
            int radius=Math.Max(1,(int)Math.Round(Dpi));
            for(int k=0;k<output.Length;k++){
                if(layers[0][k]==0){output[k]=0;continue;}
                int x=k%W,y=k/W;
                for(int r=radius;r<=radius*6;r+=radius){
                    int l=Math.Max(0,x-r),right=Math.Min(W,x+r+1);
                    int t=Math.Max(0,y-r)*pitch,b=Math.Min(H,y+r+1)*pitch;
                    int n=count[b+right]-count[b+l]-count[t+right]+count[t+l];
                    if(n<r*r)continue;
                    int total=sum[b+right]-sum[b+l]-sum[t+right]+sum[t+l];
                    white[k]=total<n*(white[k]?144:124);
                    break;
                }
                int coverage=Coverage(x,y,6*radius,white[k]);
                white[k]=coverage>=128;
                int pixel=Blend(layers[0][k],layers[1][k],coverage);
                if(pixel!=output[k]){force=true;output[k]=pixel;}
            }
            if(force)Image.WritePixels(new Int32Rect(0,0,W,H),output,W*4,0);
        }
        static byte Crossing(int a,int b){
            return (byte)(a<90 && b>180?1:b<90 && a>180?2:0);
        }
        static int Blend(int a,int b,int weight){
            if(weight==0)return a;
            if(weight==256)return b;
            int pixel=0;
            for(int shift=0;shift<32;shift+=8)
                pixel|=((((a>>shift)&255)*(256-weight)+((b>>shift)&255)*weight+128)>>8)<<shift;
            return pixel;
        }
        // Fit a local tangent to visible transitions around each occluded pixel.
        int Coverage(int x,int y,int r,bool fallback){
            int solid=fallback?256:0;
            int sx=0,sy=0,xx=0,xy=0,yy=0,n=0,gx=0,gy=0;
            int left=Math.Max(0,x-r),right=Math.Min(W-1,x+r);
            for(int j=Math.Max(0,y-r);j<=Math.Min(H-1,y+r);j++){
                for(int i=left,k=j*W+left;i<=right;i++,k++){
                    int code=edges[k];
                    if(code==0)continue;
                    for(int axis=0;axis<2;axis++,code>>=2){
                        if((code&3)==0)continue;
                        int u=2*(i-x)-1+axis,v=2*(j-y)-axis;
                        int dir=(code&3)==1?1:-1;
                        if(axis==0)gx+=dir;else gy+=dir;
                        sx+=u;sy+=v;xx+=u*u;xy+=u*v;yy+=v*v;n++;
                    }
                }
            }
            if(n<3 || 3*(gx*gx+gy*gy)<n*n)return solid;
            double a=(double)xx*n-sx*sx,b=(double)xy*n-sx*sy,c=(double)yy*n-sy*sy;
            double gap=Math.Sqrt((a-c)*(a-c)+4*b*b);
            if(gap<4*n*n || a+c-gap>3*n*n)return solid;
            double theta=.5*Math.Atan2(-2*b,c-a);
            double nx=Math.Cos(theta),ny=Math.Sin(theta);
            if(nx*gx+ny*gy<0){nx=-nx;ny=-ny;}
            double distance=(sx*nx+sy*ny)/(2*n);
            double t=Math.Max(0,Math.Min(1,.5+distance/2.2));
            return (int)(256*t*t*(3-2*t)+.5);
        }
        static int Luma(int c){return (((c>>16)&255)*54+((c>>8)&255)*183+(c&255)*19)>>8;}
    }
    sealed class Readout:FrameworkElement {
        public bool Before,Light,More,Auto;
        public ContrastFrame Frame;
        public double Scale;
        public Usage Data;
        public DateTime Now;
        static readonly Typeface normal=new Typeface("Consolas");
        static readonly Typeface bold=new Typeface(new FontFamily("Consolas"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        static readonly Typeface number=new Typeface(new FontFamily("Bahnschrift"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        static readonly Typeface chinese=new Typeface("Microsoft YaHei UI");
        static readonly Typeface heavy=new Typeface(new FontFamily("Microsoft YaHei UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        void Write(DrawingContext d,string text,Typeface face,double size,Brush color,double x,double y,bool right=false,double max=170){
            var f=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,size,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if(f.Width>max)f.SetFontSize(size*max/f.Width);
            d.DrawText(f,new Point(x-(right?f.Width:0),y-f.Height/2));
        }
        string ResetAt(int i){
            long seconds=Data.Reset[i];
            if(seconds<=0||seconds>253402200000)return "—";
            var date=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds);
            return date<=Now?"—":date.ToLocalTime().ToString("MM/dd HH:mm",CultureInfo.InvariantCulture);
        }
        protected override void OnRender(DrawingContext d){
            if(Data==null)return;
            if(!Auto){DrawLayer(d,Light);return;}
            double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            int w=(int)Math.Ceiling(Width*dpi),h=(int)Math.Ceiling(Height*dpi);
            if(Frame==null || Frame.W!=w || Frame.H!=h || Frame.Dpi!=dpi){
                if(Frame!=null)Frame.Dispose();
                Frame=new ContrastFrame(w,h,dpi);
            }
            for(int i=0;i<2;i++){
                var visual=new DrawingVisual();
                using(var dc=visual.RenderOpen())DrawLayer(dc,i==1);
                Frame.Cache(visual,i);
            }
            Frame.Update(true);
            d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,Width,Height));
            d.DrawImage(Frame.Image,new Rect(0,0,w/dpi,h/dpi));
        }
        void DrawLayer(DrawingContext d,bool Light){
            Brush main=Paint(Light?"#EFF3F2":"#1E2529"),sub=Paint(Light?"#B6C0C2":"#46535B");
            Brush red=Paint(Light?"#FF6053":"#D6281B"),rail=Paint(Light?"#596366":"#B5BDBF");
            d.PushTransform(new ScaleTransform(Scale,Scale));
            d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,236,More?201:140));
            double pin=Before?188:49;
            var laser=new Pen(red,1);
            d.DrawLine(laser,new Point(pin,52),new Point(Before?236:0,52));
            d.DrawLine(laser,new Point(pin,45),new Point(pin,59));
            d.DrawEllipse(red,null,new Point(pin,52),2.2,2.2);
            d.PushTransform(new TranslateTransform(Before?4:62,0));
            Write(d,"CODEX",heavy,12,main,0,10);
            for(int i=0;i<5;i++){
                double h=10-3*Math.Abs(i-2);
                d.DrawRectangle(red,null,new Rect(115+i*3,10-h/2,1.6,h));
            }
            Write(d,Data.Phase,heavy,11,main,170,10,true,38);
            string speed=Data.Speed<0||(Now-Data.Sample).TotalSeconds>60?"—":Data.Speed.ToString("0.0",CultureInfo.InvariantCulture);
            Write(d,speed,number,42,main,0,51,false,125);
            Write(d,"tok/s",normal,14,sub,170,59,true);
            Write(d,"近 60 秒消耗",chinese,11,sub,0,85);
            long minute=Data.Minute(Now);
            Write(d,minute<0?"—":minute.ToString("N0",CultureInfo.InvariantCulture)+" tok",bold,13,main,170,85,true,98);
            for(int i=0;i<2;i++){
                double y=110+i*19;
                int pct=Data.Left[i];
                string reset=ResetAt(i);
                if(Data.Reset[i]>0 && reset=="—")pct=-1;
                string label=i==0?"5H":"7D";
                Write(d,label,bold,13,sub,0,y);
                d.DrawRectangle(rail,null,new Rect(26,y-.75,104,1.5));
                if(pct>=0){
                    double w=1.04*pct;
                    d.DrawRectangle(main,null,new Rect(26,y-.75,w,1.5));
                    d.DrawRectangle(main,null,new Rect(25.5+w,y-2.3,1,4.6));
                }
                Write(d,pct<0?"—":pct+"%",bold,13,main,170,y,true);
                if(More){
                    double x=i*91;
                    Write(d,label+" 重置",chinese,10,sub,x,175);
                    Write(d,reset,normal,11,main,x,190);
                }
            }
            if(More){
                var samples=Data.Points.Where(v=>v.Item3>=0 && v.Item1>=Now.AddMinutes(-1)).ToList();
                double peak=Math.Max(1,samples.Select(v=>v.Item3).DefaultIfEmpty().Max());
                d.DrawLine(new Pen(rail,1),new Point(0,162),new Point(170,162));
                Point? prev=null;
                foreach(var sample in samples){
                    Point p=new Point(170-(Now-sample.Item1).TotalSeconds*170/60,161-18*sample.Item3/peak);
                    if(prev.HasValue)d.DrawLine(new Pen(red,1.2),prev.Value,p);
                    d.DrawEllipse(red,null,p,1.6,1.6);prev=p;
                }
            }
            d.Pop();d.Pop();
        }
    }
}

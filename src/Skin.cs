using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

sealed partial class Desktop {
    bool custom;
    double LensY {get{return custom?.5:.6375;}}
    static readonly string skinFile=Path.Combine(dir,"skin.txt");
    static BitmapSource LoadPng(string path){
        using(var f=File.OpenRead(path)){
            if(f.Length>33554432)throw new InvalidDataException();
            var png=new PngBitmapDecoder(f,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
            var frame=png.Frames[0];
            if(frame.PixelWidth>4096 || frame.PixelHeight>4096)throw new InvalidDataException();
            frame.Freeze();return frame;
        }
    }
    void SetSkin(string[] files){
        if(files!=null && (files.Length<1 || files.Length>2))throw new InvalidDataException();
        BitmapSource a=files==null?Camera():LoadPng(files[0]);
        BitmapSource b=files!=null && files.Length==2?LoadPng(files[1]):new TransformedBitmap(a,new ScaleTransform(-1,1));
        b.Freeze();
        viewL=a;viewR=b;custom=files!=null;
    }
    void LoadSkin(){
        try{SetSkin(!test && File.Exists(skinFile)?File.ReadAllLines(skinFile):null);}
        catch(Exception){SetSkin(null);}
    }
    void ChangeSkin(string[] files){
        try{
            SetSkin(files);
            Place();VisiblePet(true);
            Directory.CreateDirectory(dir);
            if(files==null)File.Delete(skinFile);else File.WriteAllLines(skinFile,files);
        }catch(Exception){MessageBox.Show("无法读取 PNG 或保存设置。请选择一至两张不超过 4096 × 4096 的 PNG。","OrbitCam");}
    }
    void SkinMenu(Forms.ContextMenuStrip menu){
        var skins=new Forms.ToolStripMenuItem("机身皮肤");
        menu.Items.Add(skins);
        skins.DropDownItems.Add("导入 PNG…",null,delegate{
            using(var picker=new Forms.OpenFileDialog{Multiselect=true,Filter="PNG|*.png",Title="选择一张 PNG 或两张左右视图（按文件名排序）"}){
                if(picker.ShowDialog()!=Forms.DialogResult.OK)return;
                string[] files=picker.FileNames;
                Array.Sort(files,StringComparer.OrdinalIgnoreCase);
                ChangeSkin(files);
            }
        });
        skins.DropDownItems.Add("恢复默认摄像头",null,delegate{ChangeSkin(null);});
    }
    static Brush Alloy(string a,string b,string c){
        var brush=new LinearGradientBrush();
        brush.StartPoint=new Point(.22,0);brush.EndPoint=new Point(.68,1);
        brush.GradientStops.Add(new GradientStop(((SolidColorBrush)Paint(a)).Color,0));
        brush.GradientStops.Add(new GradientStop(((SolidColorBrush)Paint(b)).Color,.55));
        brush.GradientStops.Add(new GradientStop(((SolidColorBrush)Paint(c)).Color,1));
        return brush;
    }
    static BitmapSource Camera(){
        var art=new DrawingVisual();
        using(var d=art.RenderOpen()){
            Brush shell=Alloy("#FFFFFF","#D2DDE4","#637C92"),steel=Alloy("#889FB4","#3A5164","#172333"),
                black=Paint("#0C1724"),rim=Paint("#B7CBD5"),orange=Paint("#FF6434");
            var edge=new Pen(Paint("#405267"),1.3);
            d.PushTransform(new ScaleTransform(4,4));
            d.DrawRoundedRectangle(steel,edge,new Rect(64,14,52,69),14,14);
            for(int i=0;i<4;i++)d.DrawRoundedRectangle(black,null,new Rect(62,25+i*6,56,3),1,1);
            d.DrawRoundedRectangle(shell,edge,new Rect(29,-10,122,31),8,8);
            d.DrawRoundedRectangle(steel,null,new Rect(40,6,100,7),3,3);
            d.DrawRoundedRectangle(orange,null,new Rect(47,7,22,4),2,2);
            d.DrawRoundedRectangle(black,edge,new Rect(43,51,94,35),14,14);
            d.DrawRoundedRectangle(shell,edge,new Rect(7,62,166,134),56,56);
            d.DrawRoundedRectangle(steel,edge,new Rect(6,73,154,112),50,50);
            d.DrawRoundedRectangle(black,null,new Rect(8,76,149,104),49,49);
            var center=new Point(61,127.5);
            d.DrawEllipse(shell,null,center,53,53);
            d.DrawEllipse(steel,edge,center,48,48);
            d.DrawEllipse(black,new Pen(rim,.9),center,43,43);
            for(int i=0;i<36;i++){
                d.PushTransform(new RotateTransform(i*10,61,127.5));
                d.DrawLine(new Pen(i%3==0?rim:steel,1.2),new Point(61,87),new Point(61,90));
                d.Pop();
            }
            var glass=new RadialGradientBrush{GradientOrigin=new Point(.33,.27)};
            glass.GradientStops.Add(new GradientStop(Color.FromRgb(94,141,167),0));
            glass.GradientStops.Add(new GradientStop(Color.FromRgb(8,17,31),.52));
            glass.GradientStops.Add(new GradientStop(Color.FromRgb(52,72,100),1));
            d.DrawEllipse(glass,edge,center,36,36);
            d.DrawEllipse(black,new Pen(Paint("#63798C"),1),center,23,23);
            d.DrawEllipse(Alloy("#FFB655","#FF3D26","#910F31"),null,center,16,16);
            d.DrawEllipse(Paint("#FFECBB"),null,center,7,7);
            d.DrawEllipse(Paint("#B6FFFFFF"),null,new Point(48,109),6,4);
            for(int i=0;i<5;i++)d.DrawRoundedRectangle(steel,null,new Rect(122,133+i*4,19-i,2),1,1);
            d.DrawEllipse(orange,null,new Point(132,109),4,4);
            d.DrawEllipse(Paint("#FFF8DC"),null,new Point(132,109),2,2);
            d.DrawRoundedRectangle(steel,edge,new Rect(63,182,59,12),6,6);
            d.DrawRoundedRectangle(rim,null,new Rect(76,186,34,2),1,1);
            d.Pop();
        }
        var image=new RenderTargetBitmap(720,800,96,96,PixelFormats.Pbgra32);
        image.Render(art);image.Freeze();return image;
    }
}

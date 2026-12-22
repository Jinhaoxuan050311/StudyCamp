using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Linq;

internal sealed partial class StudyNote : Form {
 static readonly string[] Colors={"#8767C8","#E98141","#369B80"};
 static readonly string[] Deep={"#5B3B97","#9D470E","#11644E"},Pale={"#EAE1FC","#FFE4BF","#CEF0DE"};
 static readonly Color Ink=Hex("#183D34");
 static Color Hex(string c){return ColorTranslator.FromHtml(c);}
 static void Fill(Graphics g,string color,float x,float y,float w,float h){using(var b=new SolidBrush(Hex(color)))g.FillRectangle(b,x,y,w,h);}
 static void Label(Graphics g,string text,string color,float px,float x,float y,bool bold,bool right,bool num){
   using(var font=new Font(num?"Consolas":"Microsoft YaHei UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
   using(var brush=new SolidBrush(Hex(color)))
   using(var format=new StringFormat{Alignment=right?StringAlignment.Far:StringAlignment.Near,LineAlignment=StringAlignment.Center})
    g.DrawString(text,font,brush,new PointF(x,y),format);
 }
 static void Star(Graphics g,int x,int y){
   string[] map={"...o...","..ooo..","ooooooo",".ooooo.","..ooo..",".oo.oo.",".o...o."};
   for(int j=0;j<7;j++)for(int i=0;i<7;i++)if(map[j][i]=='o')Fill(g,j<4?"#FFE57A":"#ECB040",x+i*3,y+j*3,3,3);
 }
 static string Pct(double v){return v.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+"%";}
 static void Box(Graphics g,string c,int x,int y,int w,int h,int r){
  Fill(g,c,x+r,y,w-2*r,h);Fill(g,c,x,y+r,r,h-2*r);Fill(g,c,x+w-r,y+r,r,h-2*r);
 }
 static void Center(Graphics g,string text,string color,float size,float x,float y,bool mono){
  using(var font=new Font(mono?"Consolas":"Microsoft YaHei UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
  using(var b=new SolidBrush(Hex(color)))
  using(var f=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
   g.DrawString(text,font,b,x,y,f);
 }
 static void Meter(Graphics g,int x,int y,int w,int h,int pieces,double percent,string color,string track,string gap){
  Fill(g,track,x,y,w,h);
  float amount=(float)(Math.Min(100,Math.Max(0,percent))*w/100);
  if(amount>0){
   Fill(g,color,x,y,amount,h);
   using(var glow=new SolidBrush(Color.FromArgb(77,255,255,255)))g.FillRectangle(glow,x,y,amount,h>=10?3:2);
   using(var edge=new SolidBrush(Color.FromArgb(34,20,18,22)))g.FillRectangle(edge,x,y+h-1,amount,1);
  }
  for(int k=1;k<pieces;k++)Fill(g,gap,x+(int)Math.Round(k*(double)w/pieces)-1,y,2,h);
 }
 // 10x10 pixel sprites for a book, pencil, trophy, headset, and quill.
 static readonly string[][] Sprites={
  new[]{"..........","####..####","#+++##+++#","#..+#..+.#","#+++#.+++#","#...#....#","#+++#.+++#","####..####","....##....",".........."},
  new[]{".......##.","......#+##",".....#+++#","....#+++#.","...#+++#..","..#+++#...",".#+++#....",".##+#.....","#++#......","###......."},
  new[]{".########.","#.#++++#.#","#.#++++#.#",".##++++##.","..#++++#..","...#++#...","....##....","....##....","..######..",".########."},
  new[]{"...####...","..#....#..",".#......#.","#........#","###....###","#+#....#+#","#+#....#+#",".##....##.",".......#..","....###..."},
  new[]{".......###",".....#+++#","....#++++#","...#++#++#","..#++#++#.","..#+#++#..","..##.##...","..###.....",".#........","#........."}
 };
 static void Sprite(Graphics g,int icon,int x,int y,string color,string light){
  var grid=Sprites[icon];
  using(var ink=new SolidBrush(Hex(color)))using(var glow=new SolidBrush(Hex(light)))
    for(int j=0;j<grid.Length;j++)for(int k=0;k<grid[j].Length;k++)if(grid[j][k]!='.')g.FillRectangle(grid[j][k]=='#'?ink:glow,x+k*2,y+j*2,2,2);
 }
 static void Arrow(Graphics g,int x,int y,string color,bool open){
   for(int k=0;k<4;k++){
    if(open)Fill(g,color,x+k,y+k*2,9-2*k,2);
    else Fill(g,color,x+2*k,y+k,2,10-2*k);
   }
 }
 int RowY(int i){return StartY+Step*i+(selected>=0&&i>selected?reveal:0);}
 static void Title(Graphics g,string text,float size,int x,int y,int width,string color){
    using(var font=new Font("Microsoft YaHei UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
    using(var b=new SolidBrush(Hex(color)))
    using(var f=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap,LineAlignment=StringAlignment.Center})
      g.DrawString(text,font,b,new RectangleF(x,y-12,width,24),f);
 }
 void Detail(Graphics g,int i,int y,Course m,Progress status){
  if(reveal<=0)return;
  var save=g.Save();g.SetClip(new Rectangle(0,y,W,reveal),CombineMode.Intersect);
  const string paper="#FFFEF2";
  Box(g,"#EADFAA",13,y,292,PanelH-5,4);
  Box(g,paper,14,y+1,290,PanelH-8,3);
  double amount=toHeight>0&&tween.Enabled?Math.Min(1,clock.Elapsed.TotalMilliseconds/175):1;
  if(m.mode=="exam"){
   for(int j=0;j<3;j++){
    var s=m.stages[j];int top=y+7+j*40;
    double p=Progress.OneDecimal(100.0*s.count/s.total);
    Sprite(g,j,26,top+6,s.count==s.total?"#8C590C":Deep[i],s.count==s.total?"#FFCE4D":Pale[i]);
    Title(g,s.title,13,55,top+10,64,"#193D33");
    Label(g,s.weight+"%","#666E5B",13,152,top+11,false,true,true);
    Label(g,s.count+"/"+s.total,"#47574C",s.total>=1000?11:13,222,top+11,true,true,true);
    Label(g,Pct(p),Deep[i],15,292,top+11,true,true,true);
    Meter(g,56,top+24,235,7,Math.Min(16,s.total),p*amount,s.count==s.total?"#E6AD2F":Colors[i],"#E8E6D3",paper);
   }
  }else{
   int top=y+7;
   Sprite(g,2,26,top+6,"#905E16","#FFCF53");
   Label(g,"本级挑战","#193D33",13,55,top+10,true,false,false);
   Label(g,"再练 "+((50-status.InLevel)/10)+" 次升至 Lv."+(status.Level+1),Deep[i],13,292,top+10,true,true,false);
   Meter(g,56,top+24,235,7,5,status.Percent*amount,Colors[i],"#E8E6D3",paper);
   for(int j=0;j<2;j++){
     int by=y+48+j*39;
     Sprite(g,j==0?3:4,26,by+5,Deep[i],Pale[i]);
     for(int k=0;k<2;k++){
      int slot=j*2+k;int x=55+k*123;
      Box(g,"#E5F3E7",x,by,113,29,3);
      Title(g,m.skills[slot].title,13,x+5,by+14,m.skills[slot].count>=1000?41:62,Deep[i]);
      Label(g,m.skills[slot].count+" 次","#193D33",m.skills[slot].count>=10000?10:12,x+106,by+14,true,true,false);
     }
   }
  }
  g.Restore(save);
 }
 static string ExamText(int days){return days==0?"今天考试":days>999?"距考 "+days+" 天":"距考试 "+days+" 天";}
 static void Countdown(Graphics g,int y,int days){
   bool soon=days<=3;
   string ink=soon?"#993B22":"#68490D";
   string light=soon?"#FFD6B8":"#FFE7A1";
   Box(g,light,202,y-10,98,21,3);
   // A small pixel hourglass.
   const int x=208;
   Fill(g,ink,x,y-6,10,2);Fill(g,ink,x,y+5,10,2);
   for(int n=0;n<3;n++){
    int dx=1+n;
    Fill(g,ink,x+dx,y-4+2*n,2,2);Fill(g,ink,x+8-dx,y-4+2*n,2,2);
    Fill(g,ink,x+dx,y+3-2*n,2,2);Fill(g,ink,x+8-dx,y+3-2*n,2,2);
   }
   Fill(g,soon?"#D45C29":"#D99C25",x+3,y+3,4,2);
   Center(g,ExamText(days),ink,days>=100?10:12,258,y,false);
 }

 void DrawNote(Graphics g){
   var now=DateTime.Now;
   const string paper="#FFF8D8";
   g.Clear(Hex(paper));g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
   Fill(g,"#174639",0,0,W,42);
   Star(g,16,10);Label(g,"学习营地","#FFF9DF",16,44,20,true,false,false);
   if(Pages>1)Center(g,"换页 "+(page+1)+"/"+Pages,"#D6EBC5",12,169,21,false);
   Box(g,readError?"#FFBA92":"#FFE38D",222,8,81,26,4);
   Center(g,readError?"读取失败":"打开看板","#234137",13,262,21,false);
   for(int i=0;i<Rows;i++){
    int top=RowY(i),y=top+18;
    Course course=Row(i);
    var mark=new Progress(course);
    bool exam=course.mode=="exam";
    int days=Progress.Days(course,now);
    bool active=selected==i&&toHeight>0, hot=i==hover;
    string bg=hot?"#FFF0B7":paper;
    if(hot)Box(g,bg,8,top+1,W-16,Step-5,4);
    Arrow(g,17,y-4,hot||active?Deep[i]:"#637663",active);
    Title(g,course.title,15,32,y,114,"#193D33");
    string lv=mark.Finished?(mark.Ready?"Lv.10 就绪":"Lv.9 自测"):"Lv."+mark.Level+(exam?"/10":"");
    Box(g,Pale[i],149,y-11,81,23,3);
    Center(g,lv,Deep[i],mark.Finished||lv.Length>8?12:15,189,y,!mark.Finished);
    Label(g,Pct(mark.Percent),"#163D33",16,W-16,y,true,true,true);
    Meter(g,18,top+35,days>=0||!exam?176:W-36,12,exam?10:5,mark.Percent,Colors[i],"#E4DFC0",bg);
    if(days>=0)Countdown(g,top+41,days);
    if(!exam)Center(g,mark.InLevel+" / 50 XP",Deep[i],14,251,top+41,true);
    if(i==selected)Detail(g,i,top+Step,course,mark);
   }
   int h=NoteHeight;
   using(var fold=new SolidBrush(Hex("#E4CD82")))g.FillPolygon(fold,new[]{new Point(W-19,h-19),new Point(W,h-19),new Point(W-19,h)});
 }
 protected override void OnPaint(PaintEventArgs e){e.Graphics.ScaleTransform(scale,scale);DrawNote(e.Graphics);}
 static Icon IconStar(){
  using(var bmp=new Bitmap(32,32))using(var g=Graphics.FromImage(bmp)){
   g.Clear(Ink);Star(g,5,5);
   var h=bmp.GetHicon();try{using(var icon=Icon.FromHandle(h))return (Icon)icon.Clone();}finally{DestroyIcon(h);}
  }
 }
}

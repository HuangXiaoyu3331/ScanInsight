using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using static Store;

partial class Client:Form{
 static Color C(int v)=>Color.FromArgb((v>>16)&255,(v>>8)&255,v&255);
 static Color bg=C(0x101419),panel=C(0x191f27),edge=C(0x303944),accent=C(0x50e2c4),fg=C(0xe6ebf1),muted=C(0x9baabd),box=C(0x202731),sel=C(0x193637),gold=C(0xffc361),black=C(0x06080b);
 static Color[] colors={muted,C(0x75b7ff),gold,accent};
 Session s=new Session();
 List<Entry> all=new List<Entry>(),rows=new List<Entry>();
 Entry cur; int index,top,offset;
 Pic current=>cur?.Pics.ElementAtOrDefault(index);
 bool single,busy,updating,dirty,full,stats;
 string message="",saveState="本地自动保存"; DateTime until;
 float zoom=1,panX,panY,bright=1.45f,contrast=1;
 int rotation;Point start;bool dragging;int slider;
 TextBox query=new TextBox(),note=new TextBox();
 ToolTip tips=new ToolTip{InitialDelay=380,ReshowDelay=100,AutoPopDelay=12000};
 System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=400};
 Dictionary<Pic,Bitmap> thumbs=new Dictionary<Pic,Bitmap>();
 Dictionary<Entry,Bitmap> icons=new Dictionary<Entry,Bitmap>();
 Bitmap original;
 int batch,view,iconGen;
 SemaphoreSlim decoder=new SemaphoreSlim(1);
 Task images=Task.CompletedTask,big=Task.CompletedTask;
 bool closed;
 float scale=1;int W,H,L,R,A,B;Rectangle area;
 List<(Rectangle r,Action fn,string tip,int pic)> hits=new List<(Rectangle,Action,string,int)>();
 Graphics g; Dictionary<int,Font> fonts=new Dictionary<int,Font>();
 string hover="";
 public Client(){
  Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  Text="ScanInsight   —   六面扫无读分析";BackColor=bg;ForeColor=fg;
  DoubleBuffered=true;ResizeRedraw=true;KeyPreview=true;AutoScaleMode=AutoScaleMode.None;
  MinimumSize=new Size(980,650);ClientSize=new Size(1440,900);StartPosition=FormStartPosition.CenterScreen;
  WindowState=FormWindowState.Maximized;AllowDrop=true;
  foreach(var t in new[]{query,note}){t.BackColor=bg;t.BorderStyle=BorderStyle.None;t.ForeColor=fg;Controls.Add(t);}
  note.Multiline=true;note.ScrollBars=ScrollBars.Vertical;note.MaxLength=2000;
  query.TextChanged+=(o,e)=>{if(updating)return;s.Query=query.Text;Filter();};
  note.TextChanged+=(o,e)=>{if(updating||cur==null)return;Edit();cur.Note=note.Text;};
  DragEnter+=(o,e)=>e.Effect=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
  DragDrop+=async(o,e)=>{string p=((string[])e.Data.GetData(DataFormats.FileDrop))[0];await LoadPath(Directory.Exists(p)?p:Path.GetDirectoryName(p));};
  timer.Tick+=(o,e)=>{if(dirty&&Flush()&&(s.State>=0||s.Category>=0||s.Errors)){var first=rows.Skip(top).FirstOrDefault();Filter(false);top=Math.Max(0,rows.IndexOf(first));LoadIcons();Invalidate();}if(message!=""&&DateTime.Now>=until){message="";Invalidate();}};timer.Start();
  FormClosing+=(o,e)=>{if(reporting!=null){reporting.Cancel();e.Cancel=true;return;}if(!Flush(true)){e.Cancel=true;return;}closed=true;batch++;view++;iconGen++;timer.Stop();ClearImages();};
  FormClosed+=(o,e)=>{foreach(var f in fonts.Values)f.Dispose();tips.Dispose();};
 }
 async Task Start(string path){
  try{s=Restore();}catch(Exception ex){Warn(ex.Message);}
  if(path==null)path=s.Path;
  if(!string.IsNullOrWhiteSpace(path))await LoadPath(path);
 }
 void Warn(string t)=>MessageBox.Show(this,t,"ScanInsight",MessageBoxButtons.OK,MessageBoxIcon.Information);
 void Toast(string t){message=t;until=DateTime.Now.AddSeconds(3);Invalidate();}
 void Edit(){cur.Edit();dirty=true;saveState="保存中…";Invalidate();}
 bool Flush(bool session=false){
  try{
   if(dirty&&cur!=null){Save(cur);dirty=false;saveState="✓ 已保存";Invalidate();}
   if(session){s.Current=cur?.Dir??s.Current;s.Photo=current?.Name??"";Write(Config,s);}
   return true;
  }catch(Exception ex){saveState="写入失败";Toast("写入失败，请检查权限或磁盘空间："+ex.Message);return false;}
 }
 async Task LoadPath(string path){
  if(busy||!Flush())return;
  busy=true;batch++;view++;iconGen++;note.Enabled=query.Enabled=false;Invalidate();
  try{
   path=new DirectoryInfo(path).FullName;
   var result=await Task.Run(()=>Scan(path));if(closed)return;
   if(!string.Equals(path,s.Path,StringComparison.OrdinalIgnoreCase)){s=new Session{Path=path};top=0;}
   string last=cur?.Dir??s.Current,photo=current?.Name??s.Photo;
   batch++;view++;iconGen++;ClearImages();all=result;cur=null;
   updating=true;query.Text=s.Query;updating=false;
   Filter(false);var next=rows.Find(e=>e.Dir==last)??rows.FirstOrDefault();
   SelectEntry(next,next?.Pics.FindIndex(p=>p.Name==photo)??0);
  }catch(Exception ex){if(cur!=null){images=LoadThumbs(cur,++batch);LoadIcons();if(single&&original==null)Open(index);}Warn("无法载入目录，原记录已保留。\n"+ex.Message);}
  finally{busy=false;note.Enabled=query.Enabled=true;ActiveControl=null;Invalidate();}
 }
 void ClearImages(){ClearThumbs();foreach(var b in icons.Values)b.Dispose();icons.Clear();}
 void ClearThumbs(){foreach(var b in thumbs.Values)b.Dispose();thumbs.Clear();original?.Dispose();original=null;}
 void Filter(bool select=true){
  if(!Flush())return;
  rows=all.Where(e=>(s.State<0||s.State==e.State)&&(s.Category<0||s.Category==e.Cat)&&(!s.Errors||e.Issues()!="")&&(e.Id.IndexOf(s.Query.Trim(),StringComparison.OrdinalIgnoreCase)>=0||e.When().Contains(s.Query.Trim()))).ToList();
  if(s.Reverse)rows.Reverse();top=0;
  if(select)SelectEntry(rows.Contains(cur)?cur:rows.FirstOrDefault());
 }
 int visible=>Math.Max(1,(H-287)/66);
 void SelectEntry(Entry e,int i=0){
  if(!Flush())return;
  batch++;view++;ClearThumbs();cur=e;single=false;index=Math.Max(0,i);offset=index/9*3;Reset();
  updating=true;note.Text=e?.Note??"";updating=false;saveState="本地自动保存";
  message="";int pos=rows.IndexOf(e);if(pos<top||pos>=top+visible)top=Math.Max(0,pos-visible/2);
  if(e!=null){images=LoadThumbs(e,batch);if(e.Issues()!="")Toast(e.Issues());}
  LoadIcons();Invalidate();
 }
 async Task<Bitmap> Decode(Entry e,Pic p,int w,Func<bool> valid){
  await decoder.WaitAsync();
  try{
   if(!valid())return null;
   var bmp=await Task.Run(()=>Pic.Decode(Path.Combine(e.Dir,p.Name),w));
   if(!valid()){bmp.Dispose();return null;}return bmp;
  }catch(Exception ex){
   if(valid()&&w!=96){p.Error=ex.Message;e.Review();p.Seen=false;dirty=true;Toast("加载失败，可按 F5 重试："+p.Name);}
   return null;
  }finally{decoder.Release();}
 }
 async Task LoadThumbs(Entry e,int id){
  var window=e.Pics.Skip(offset*3).Take(9).ToList();
  foreach(var old in thumbs.Keys.Where(p=>!window.Contains(p)).ToList()){thumbs[old].Dispose();thumbs.Remove(old);}
  foreach(var p in window){
   if(thumbs.ContainsKey(p))continue;
   if(id!=batch||closed)return;
   var b=await Decode(e,p,420,()=>!closed&&batch==id);
   if(b!=null){thumbs[p]=b;Invalidate();}
  }
 }
 async void LoadIcons(){
  int gen=++iconGen;
  var entries=rows.Skip(top).Take(visible+2).ToList();
  foreach(var old in icons.Keys.Where(e=>!entries.Contains(e)).ToList()){icons[old].Dispose();icons.Remove(old);}
  foreach(var e in entries){
   if(closed||gen!=iconGen)return;
   if(icons.ContainsKey(e)||e.Pics.Count==0)continue;
   var b=await Decode(e,e.Pics[0],96,()=>!closed&&gen==iconGen);
   if(b!=null){icons[e]=b;Invalidate();}
  }
 }
 void Reset(){zoom=1;panX=panY=0;rotation=0;dragging=false;}
 void Grid(){single=false;view++;original?.Dispose();original=null;Reset();offset=index/9*3;if(cur!=null)images=LoadThumbs(cur,++batch);Invalidate();}
 async Task OpenPhoto(int i){
  if(cur==null||i<0||i>=cur.Pics.Count){Toast("已到照片边界");return;}
  message="";single=true;index=i;int id=++view;var p=current;Reset();original?.Dispose();original=null;Invalidate();
  var b=await Decode(cur,p,0,()=>!closed&&view==id);
  if(b==null)return;
  original=b;p.W=b.Width;p.H=b.Height;p.Error="";
  if(!p.Seen){dirty=true;p.Seen=true;}Invalidate();
 }
 void Open(int i){big=OpenPhoto(i);}
 void StepEvent(int n){int i=rows.IndexOf(cur)+n;if(i>=0&&i<rows.Count)SelectEntry(rows[i]);else Toast("已到事件边界");}
 void Finish(int state){
  if(cur==null||busy)return;
  if(state==3){
   if(cur.Pics.Count==0){Toast("空目录只能待复核");return;}
   if(cur.Cat<0){Toast("请为包裹选择一个无读原因");return;}
   if(cur.Typical==""){Toast("请点击照片右上角的 ☆ 选一张典型照片");return;}
   if(!images.IsCompleted){Toast("正在加载缩略图，请稍后完成");return;}
   if(cur.Pics.Any(p=>p.Error!="")){Toast("有照片读取失败，请按 F5 重试或标为待复核");return;}
   if(cur.Cat==3&&(string.IsNullOrWhiteSpace(cur.Note)||cur.Tags.Count==0)){Toast("请选择现象并填写分析备注");return;}
  }
  if(state==2)cur.Review();cur.State=state;dirty=true;
  if(!Flush())return;
  var prev=cur;int pos=rows.IndexOf(cur);
  var next=rows.Skip(pos+1).Concat(rows.Take(Math.Max(0,pos))).FirstOrDefault(e=>e.State<2&&e!=prev);
  Filter(false);SelectEntry(next??(rows.Contains(prev)?prev:rows.FirstOrDefault()));Toast(States[state]+(next==null?"，当前范围没有其他未处理事件":"，已切换至下一件"));
 }
 void Star(int i){
  var p=cur.Pics[i];
  if(p.Error!=""||(!thumbs.ContainsKey(p)&&!(single&&i==index&&original!=null))){Toast("请在照片加载成功后再选择");return;}
  Edit();index=i;cur.Typical=cur.Typical==p.Name?"":p.Name;
  if(cur.Typical=="")cur.Featured=false;
 }
 void ToggleFeatured(){
  if(cur==null||cur.Typical==""){Toast("请先选定一张典型照片");return;}
  cur.Featured=!cur.Featured;dirty=true;
  if(Flush())Toast(cur.Featured?"已选入报告，精简版优先展示":"已取消精选，仍可被自动抽取");
  Invalidate();
 }
 void Zoom(float factor,float x,float y){
  if(!single){Open(index);return;}
  float before=zoom;zoom=Math.Max(.08f,Math.Min(48,zoom*factor));x-=area.X+area.Width/2;y-=area.Y+area.Height/2;
  panX=x-(x-panX)*zoom/before;panY=y-(y-panY)*zoom/before;Invalidate();
 }
 float Fit(Bitmap b,Rectangle r,bool rot)=>Math.Min((float)r.Width/(rot?b.Height:b.Width),(float)r.Height/(rot?b.Width:b.Height));
 void DrawPic(Bitmap b,Rectangle r,bool large){
  var state=g.Save();g.SetClip(r,CombineMode.Intersect);
  g.TranslateTransform(r.X+r.Width/2f+(large?panX:0),r.Y+r.Height/2f+(large?panY:0));
  if(large)g.RotateTransform(rotation*90);
  float f=Fit(b,r,large&&rotation%2==1)*(large?zoom:1);
  int w=Math.Max(1,(int)(b.Width*f)),h=Math.Max(1,(int)(b.Height*f));
  g.InterpolationMode=f*scale>=1?InterpolationMode.NearestNeighbor:InterpolationMode.Bilinear;
  g.PixelOffsetMode=PixelOffsetMode.Half;
  using(var ia=new ImageAttributes()){
   float k=contrast*bright,m=(1-contrast)*.5f;
   ia.SetColorMatrix(new ColorMatrix{Matrix00=k,Matrix11=k,Matrix22=k,Matrix40=m,Matrix41=m,Matrix42=m});
   g.DrawImage(b,new Rectangle(-w/2,-h/2,w,h),0,0,b.Width,b.Height,GraphicsUnit.Pixel,ia);
  }
  g.Restore(state);
 }

 Font F(int size,bool bold=false){
  int k=size*2+(bold?1:0);
  if(!fonts.ContainsKey(k))fonts[k]=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
  return fonts[k];
 }
 void Box(Rectangle r,Color c,int radius=0,Color? border=null){
  using(var b=new SolidBrush(c))using(var p=new GraphicsPath()){
   if(radius==0)p.AddRectangle(r);else{
    int d=radius*2;p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();}
   g.FillPath(b,p);if(border.HasValue)using(var pen=new Pen(border.Value,1))g.DrawPath(pen,p);
  }
 }
 void T(string text,Rectangle r,Color c,int size=14,bool bold=false,int align=0){
  using(var b=new SolidBrush(c))using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=(StringAlignment)align,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
   g.DrawString(text,F(size,bold),b,r,fmt);
 }
 void Hit(Rectangle r,Action a,string tip="",int i=-1)=>hits.Add((r,a,tip,i));
 void Btn(string text,Rectangle r,Action a,bool on=false,string tip="",bool plain=false,int size=13){
  bool over=r.Contains(PointToClientLogical());
  if(!plain||over||on)Box(r,on?sel:over?edge:box,5,on?accent:edge);
  T(text,r,on?accent:fg,size,false,1);Hit(r,a,tip);
 }
 Point PointToClientLogical(){var p=PointToClient(Cursor.Position);return new Point((int)(p.X/scale),(int)(p.Y/scale));}
 void Place(TextBox t,Rectangle r){
  var bounds=new Rectangle((int)(r.X*scale),(int)(r.Y*scale),(int)(r.Width*scale),(int)(r.Height*scale));
  if(t.Font!=F((int)(14*scale)))t.Font=F((int)(14*scale));
  if(t.Bounds!=bounds)t.Bounds=bounds;
 }
 protected override void OnPaint(PaintEventArgs e){
  g=e.Graphics;hits.Clear();scale=Math.Max(.65f,Math.Min(Math.Min(ClientSize.Width/1110f,ClientSize.Height/690f),g.DpiX/96f));
  W=(int)(ClientSize.Width/scale);H=(int)(ClientSize.Height/scale);L=Math.Max(232,Math.Min(310,W*18/100));R=W-Math.Max(288,Math.Min(360,W*22/100));A=L+16;B=R-16;
  g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
  g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
  Box(new Rectangle(0,0,W,60),panel);Box(new Rectangle(0,59,W,1),edge);
  g.DrawIcon(Icon,new Rectangle(15,12,35,35));T("ScanInsight",new Rectangle(54,0,155,58),fg,21,true);
  Btn("无读分析",new Rectangle(219,12,100,35),()=>{stats=false;Invalidate();},!stats,"",true,15);
  Btn("统计概览",new Rectangle(332,12,100,35),()=>{stats=true;Invalidate();},stats,"",true,15);
  Btn("打开目录",new Rectangle(W-470,12,102,35),Browse,false,"Ctrl + O　也可拖入文件夹");
  Btn("刷新",new Rectangle(W-358,12,64,35),RefreshData,false,"F5");
  Btn("导出明细",new Rectangle(W-284,12,94,35),ExportCsv);
  Btn("导出 PDF 报告",new Rectangle(W-180,12,114,35),ExportReport,all.Count>0&&all.All(Report.Ready),"全部包裹完成后导出，包含整个目录的典型照片");
  Btn("?",new Rectangle(W-54,12,38,35),HelpInfo);
  Box(new Rectangle(0,H-30,W,30),panel);
  T("●",new Rectangle(15,H-30,18,30),accent,11);
  T((all.Count==0?"本地离线":new DirectoryInfo(s.Path).Name+"   "+all.Count+" 件 / "+all.Sum(x=>x.Pics.Count)+" 张     "+(cur?.Id??"")),new Rectangle(33,H-30,W-590,30),muted,12);
  T("↑ ↓ 切换事件      ← → 切换照片      Enter 完成      Esc 返回多图      F11 全屏",new Rectangle(W-570,H-30,550,30),muted,12,false,2);
  query.Visible=all.Count>0;note.Visible=cur!=null&&!stats;
  if(all.Count==0){
   int x=W/2,y=H/2;
   T("ScanInsight",new Rectangle(0,y-145,W,60),accent,38,true,1);
   T("六面扫无读照片分析",new Rectangle(0,y-80,W,45),fg,23,true,1);
   T("拖入线路目录或单个事件文件夹，照片仅在本机读取",new Rectangle(0,y-22,W,28),muted,15,false,1);
   Btn("打开照片目录",new Rectangle(x-100,y+35,200,46),Browse,true);
   Btn("输入目录路径",new Rectangle(x-100,y+92,200,36),EnterPath,false,"",true);
  }else{
   DrawList();
   if(stats)DrawStats();
   else if(cur!=null){DrawCenter();DrawRight();}
   else T("没有符合条件的事件",new Rectangle(L,60,W-L,H-90),muted,18,false,1);
  }
  if(busy||message!=""){
   var r=new Rectangle(A,H-138,B-A,43);Box(r,accent,6);T(busy?(reporting==null?"正在读取目录…":reportStatus):message,r,bg,14,true,1);
  }
 }
 void DrawList(){
  Box(new Rectangle(0,60,L,H-90),panel);
  T("事件列表   "+rows.Count,new Rectangle(16,70,L-110,32),fg,16,true);
  Btn(s.Errors?"仅异常":"异常",new Rectangle(L-112,72,65,29),()=>{s.Errors=!s.Errors;Filter();},s.Errors,"仅看读图失败、空目录或有跳过项的事件",true,12);
  Btn(s.Reverse?"↑":"↓",new Rectangle(L-45,72,31,29),()=>{s.Reverse=!s.Reverse;Filter();},false,"反转时间排序",true,17);
  Box(new Rectangle(14,112,L-28,34),bg,5,edge);T("查找",new Rectangle(21,112,40,34),muted,12);
  Place(query,new Rectangle(59,119,L-98,22));Btn("×",new Rectangle(L-44,115,25,27),()=>query.Clear(),false,"清空时间或目录名",true);
  int w=(L-36)/2;
  Btn((s.State<0?"全部状态":States[s.State])+" ▾",new Rectangle(14,156,w,31),()=>ShowOptions(States,"全部状态",v=>{s.State=v;Filter();}));
  Btn((s.Category<0?"全部分类":Cats[s.Category])+" ▾",new Rectangle(22+w,156,w,31),()=>ShowOptions(ReasonOrder.Select(k=>Cats[k]).ToArray(),"全部分类",v=>{s.Category=v<0?-1:ReasonOrder[v];Filter();}));
  top=Math.Min(top,Math.Max(0,rows.Count-visible));
  for(int j=0;j<visible&&j+top<rows.Count;j++){
   var d=rows[top+j];int y=198+j*66;var r=new Rectangle(0,y,L,65);
   if(cur==d){Box(r,sel);Box(new Rectangle(0,y,3,65),accent);}
   if(icons.TryGetValue(d,out Bitmap b))DrawPic(b,new Rectangle(11,y+10,46,45),false);
   if(d.Featured)T("◆",new Rectangle(9,y+2,22,22),gold,15,true);
   string t=d.When();T(t.Length==23?t.Substring(11):d.Id,new Rectangle(65,y+7,L-113,25),cur==d?accent:fg,14,true);
   T((t.Length==23?t.Substring(0,10):t)+"  "+d.Pics.Count+" 张",new Rectangle(65,y+31,L-105,25),muted,12);
   T(States[d.State],new Rectangle(L-53,y+13,49,32),colors[d.State],12,false,1);
   Box(new Rectangle(0,y+65,L,1),edge);Hit(r,()=>{stats=false;SelectEntry(d);},d.Id+"  "+d.Issues());
  }
  int n=rows.Count(d=>d.State==3);
  T("分析进度",new Rectangle(16,H-91,103,32),fg);T(n+" / "+rows.Count,new Rectangle(115,H-91,L-133,32),fg,14,true,2);
  Box(new Rectangle(16,H-52,L-32,5),edge);if(n>0)Box(new Rectangle(16,H-52,(L-32)*n/rows.Count,5),accent);
 }
 void DrawCenter(){
  int w=B-A;
  Btn("‹",new Rectangle(A,74,29,32),()=>StepEvent(-1),false,"上一件",true,22);
  T(cur.When(),new Rectangle(A+34,72,224,36),fg,16,true);
  Btn("›",new Rectangle(A+250,74,29,32),()=>StepEvent(1),false,"下一件",true,22);
  T("共 "+cur.Pics.Count+" 张",new Rectangle(A+290,75,78,31),muted,13);
  Btn("多图",new Rectangle(B-128,74,59,32),Grid,!single);
  Btn("单图",new Rectangle(B-63,74,63,32),()=>Open(index),single);
  area=new Rectangle(A,120,w,H-215);
  if(current==null){T("空目录，已列入待复核",area,muted,16,false,1);return;}
  if(single){
   Box(area,black,5);
   if(original!=null)DrawPic(original,area,true);
   else T(current.Error!=""?"读取失败，按 F5 重试":"正在加载原图…",area,muted,16,false,1);
   Hit(area,()=>{},Path.Combine(cur.Dir,current.Name),index);
   Badge(index,area);
   Btn("‹",new Rectangle(A+9,area.Y+area.Height/2-18,35,40),()=>Open(index-1),false,"上一张",false,21);
   Btn("›",new Rectangle(B-44,area.Y+area.Height/2-18,35,40),()=>Open(index+1),false,"下一张",false,21);
  }else{
   int cw=(w-16)/3,ch=(area.Height-16)/3;
   for(int j=0;j<9;j++){
    int i=offset*3+j;if(i>=cur.Pics.Count)break;
    Rectangle r=new Rectangle(A+j%3*(cw+8),area.Y+j/3*(ch+8),cw,ch);
    var p=cur.Pics[i];Box(r,black,5);
    if(thumbs.TryGetValue(p,out Bitmap bmp))DrawPic(bmp,r,false);
    else T(p.Error==""?"…":"读取失败",r,muted,13,false,1);
    using(var pen=new Pen(i==index?accent:edge,i==index?2:1))g.DrawRectangle(pen,r);
    Hit(r,()=>{index=i;Invalidate();},p.Name+"  "+p.Error+"  "+p.Note,i);Badge(i,r);
   }
  }
  int y=H-92;
  var file=new Rectangle(A,y,w,23);
  T(current.Name+(current.W>0?"   "+current.W+" × "+current.H:"")+"   "+current.Note,file,muted,12);
  Hit(file,PhotoNote,Path.Combine(cur.Dir,current.Name)+"\n点击填写单图备注，右键设置方位");
  y+=26;
  Slider("亮度",A,y,bright,3,1);Slider("对比",A+117,y,contrast,2,2);
  int x=A+236;
  Btn("−",new Rectangle(x,y,26,28),()=>Zoom(.8f,(A+B)/2,area.Y+area.Height/2),false,"缩小",true,17);
  Btn(single&&original!=null?(Fit(original,area,rotation%2!=0)*zoom*scale).ToString("P0"):"适应",new Rectangle(x+27,y,58,28),()=>{Reset();Invalidate();},false,"适应窗口",true,12);
  Btn("+",new Rectangle(x+86,y,26,28),()=>Zoom(1.25f,(A+B)/2,area.Y+area.Height/2),false,"放大",true,17);
  Btn("1:1",new Rectangle(x+115,y,36,28),()=>SetSize(false),false,"原始像素",true);
  Btn("宽",new Rectangle(x+154,y,30,28),()=>SetSize(true),false,"适应宽度",true);
  Btn("↻",new Rectangle(x+188,y,32,28),()=>{if(!single)Open(index);rotation=(rotation+1)%4;panX=panY=0;Invalidate();},false,"旋转 90°",true,18);
  Btn("还原",new Rectangle(B-53,y,53,28),()=>{Reset();bright=contrast=1;Invalidate();},false,"原始亮度和对比度",true);
 }
 void Badge(int i,Rectangle r){
  Pic p=cur.Pics[i];string n=No(p.Name);
  string label=(i+1).ToString("00")+(p.Seen?" ✓":"")+(s.Labels.TryGetValue(n,out string alias)?" "+alias:"");
  var tag=new Rectangle(r.X+8,r.Y+8,Math.Min(r.Width-56,label.Length*13+12),24);
  Box(tag,i==index&&!single?accent:panel,4);T(label,tag,i==index&&!single?bg:fg,12,true,1);
  var star=new Rectangle(r.Right-35,r.Y+7,28,27);
  Box(star,panel,4);bool on=p.Name==cur.Typical;T(on?"★":"☆",star,on?gold:fg,17,false,1);Hit(star,()=>Star(i),on?"取消典型照片":"设为本包裹的典型照片");
 }
 void Slider(string label,int x,int y,float value,float max,int id){
  T(label,new Rectangle(x,y,35,28),muted,13);Box(new Rectangle(x+36,y+13,67,3),edge);
  int n=(int)((value-.2f)/(max-.2f)*67);Box(new Rectangle(x+36,y+13,n,3),accent);Box(new Rectangle(x+31+n,y+9,10,10),accent,5);
  Hit(new Rectangle(x+32,y,78,28),()=>{slider=id;Slide(PointToClientLogical().X);},value.ToString("P0"));
 }
 void Slide(int x){float p=Math.Max(0,Math.Min(1,(x-A-36-(slider-1)*117)/67f));if(slider==1)bright=.2f+p*2.8f;else contrast=.2f+p*1.8f;Invalidate();}
 async void SetSize(bool width){if(!single)Open(index);await big;if(original==null)return;
  float fit=Fit(original,area,rotation%2!=0);zoom=(width?(float)area.Width/(rotation%2==0?original.Width:original.Height):1/scale)/fit;panX=panY=0;Invalidate();}

 void DrawRight(){
  Box(new Rectangle(R,60,W-R,H-90),panel);
  int x=R+16,w=W-R-32;
  T("分析判定",new Rectangle(x,69,105,42),fg,16,true);
  Btn(saveState,new Rectangle(W-143,75,127,31),History,false,"查看历史结论",true,12);
  Box(new Rectangle(R,119,W-R,1),edge);
  bool compact=H<875;
  int y=128,step=compact?Math.Min(43,35+(H-690)/6):Math.Min(46,35+(H-875)/8);
  T("包裹无读原因  *   单选",new Rectangle(x,y,w,26),fg,14,true);y+=32;
  int columns=compact?2:1,cw=(w+6)/columns-6;
  for(int i=0;i<ReasonOrder.Length;i++){
   int k=ReasonOrder[i];var r=new Rectangle(x+i%columns*(cw+6),y+i/columns*step,compact&&i==ReasonOrder.Length-1&&i%2==0?w:cw,step-6);bool on=cur.Cat==k;
   Box(r,on?sel:box,5,on?accent:edge);
   T((compact?"  ":"  "+new[]{"▥","◩","⊘","?","☀","◫","▧"}[k]+"    ")+Cats[k],r,on?accent:fg,compact?13:14);
   T(on?"●  ":"○  ",r,on?accent:muted,16,false,2);
   Hit(r,()=>{if(cur.Cat!=k){Edit();cur.Cat=k;}},Cats[k]);
  }
  y+=step*((ReasonOrder.Length+columns-1)/columns);
  y+=H>=830?15:4;
  T("现象标签",new Rectangle(x,y,85,25),fg,14,true);T("可多选",new Rectangle(x+75,y,w-75,25),muted,12);
  y+=30;
  int col=x;
  foreach(var tag in Tags){
   int tw=tag.Length*12+18;
   if(col+tw>x+w){col=x;y+=32;}
   Btn(tag,new Rectangle(col,y,tw,26),()=>{Edit();if(!cur.Tags.Remove(tag))cur.Tags.Add(tag);},cur.Tags.Contains(tag),"",false,12);
   col+=tw+5;
  }
  y+=H>=830?49:33;
  T("典型照片  *   单选",new Rectangle(x,y,w-105,32),fg,14,true);
  if(current!=null)Btn((current.Name==cur.Typical?"★ 取消 ":"☆ 选用 ")+(index+1).ToString("00"),new Rectangle(x+w-105,y,105,31),()=>Star(index),false,"",true);
  y+=34;
  int chosen=cur.Pics.FindIndex(p=>p.Name==cur.Typical);
  if(chosen<0)T("点击照片右上角的 ☆ 选一张典型照片",new Rectangle(x,y,w,29),muted,12);
  else{
   Btn("★  第 "+(chosen+1).ToString("00")+" 张  查看",new Rectangle(x,y,w-123,28),()=>Open(chosen),true,cur.Typical);
   Btn(cur.Featured?"◆ 已精选":"◇ 选入报告",new Rectangle(x+w-115,y,115,28),ToggleFeatured,cur.Featured,"精简报告中优先展示此包裹的典型照片");
  }
  y+=H>=830?53:35;
  T("分析备注",new Rectangle(x,y,100,28),fg,14,true);
  Btn("单图备注",new Rectangle(x+w-92,y,92,28),PhotoNote,false,current?.Note??"",true);
  y+=30;
  int ht=Math.Max(30,H-113-y);
  Box(new Rectangle(x,y,w,ht),bg,5,edge);Place(note,new Rectangle(x+7,y+5,w-13,ht-10));
  Btn("待复核",new Rectangle(x,H-90,86,42),()=>Finish(2));
  var done=new Rectangle(x+96,H-90,w-96,42);Box(done,accent,6);T("完成并下一件  ›",done,bg,14,true,1);Hit(done,()=>Finish(3),"Enter");
 }
 void DrawStats(){
  int x=L+48,y=H<800?72:105,w=W-x-48;
  int done=rows.Count(e=>e.State==3);
  T("统计概览    /    当前筛选范围",new Rectangle(x,y,w,40),fg,21,true);
  y+=54;T(rows.Count+" 个事件     "+rows.Sum(e=>e.Pics.Count)+" 张照片     完成率  "+(rows.Count==0?"暂无数据":((double)done/rows.Count).ToString("P1")),new Rectangle(x,y,w,36),muted,16);
  y+=52;
  for(int i=0;i<4;i++){int k=i;Btn(States[k]+"   "+rows.Count(e=>e.State==k),new Rectangle(x+i*w/4,y,w/4-15,52),()=>{s.State=k;stats=false;Filter();},false,"查看事件",false,16);}
  y+=83;T("无读分类   /   按已完成事件统计",new Rectangle(x,y,w,32),fg,16,true);y+=43;
  foreach(int k in ReasonOrder){
   int n=rows.Count(e=>e.State==3&&e.Cat==k);
   Btn(Cats[k],new Rectangle(x,y,148,35),()=>{s.State=3;s.Category=k;stats=false;Filter();},false,"查看事件",true);
   Box(new Rectangle(x+170,y+10,w-349,14),edge);if(n>0)Box(new Rectangle(x+170,y+10,(w-349)*n/done,14),accent);
   T(n+" 件    "+(done==0?"暂无数据":((double)n/done).ToString("P1")),new Rectangle(x+w-176,y,165,35),fg,15,false,2);y+=H<800?35:45;
  }
  T("现象标签   /   已完成事件可多选",new Rectangle(x,y,w,33),fg,16,true);y+=40;
  for(int i=0;i<Tags.Length;i++)T(Tags[i]+"    "+rows.Count(e=>e.State==3&&e.Tags.Contains(Tags[i])),new Rectangle(x+i%5*w/5,y+i/5*33,w/5,30),muted,14);
 }
 void ShowOptions(string[] items,string first,Action<int> fn){
  var m=new ContextMenuStrip{BackColor=panel,ForeColor=fg,ShowImageMargin=false};
  if(first!=null)m.Items.Add(first,null,(o,e)=>fn(-1));
  for(int i=0;i<items.Length;i++){int k=i;m.Items.Add(items[i],null,(o,e)=>fn(k));}
  m.Closed+=(o,e)=>BeginInvoke(new Action(()=>m.Dispose()));m.Show(Cursor.Position);
 }
 void PhotoNote(){if(current==null)return;string text=Ask("单图备注   "+current.Name,current.Note);if(text!=null){Edit();current.Note=text;}}
 void History(){Warn(cur.History.Count==0?"暂无历史结论":string.Join("\n",cur.History.AsEnumerable().Reverse().Take(10)));}
 void LabelPhoto(int i){
  string no=No(cur.Pics[i].Name);if(no==""){Toast("文件名没有序号");return;}
  string alias=Ask("序号 "+no+" 的相机方位（仅在确认对应关系后设置，留空清除）",s.Labels.TryGetValue(no,out var name)?name:"");
  if(alias!=null){if(alias.Trim()=="")s.Labels.Remove(no);else s.Labels[no]=alias.Trim();Invalidate();}
 }
 string Ask(string title,string value){
  using(var d=new Form{Text=title,ClientSize=new Size(560,130),StartPosition=FormStartPosition.CenterParent,BackColor=panel,ForeColor=fg,MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
   var t=new TextBox{Text=value,Font=F(15),BackColor=bg,ForeColor=fg,Bounds=new Rectangle(16,22,528,33)};
   var ok=new Button{Text="确定",DialogResult=DialogResult.OK,Bounds=new Rectangle(328,74,100,34)};
   var cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(440,74,100,34)};
   d.Controls.AddRange(new Control[]{t,ok,cancel});d.AcceptButton=ok;d.CancelButton=cancel;
   return d.ShowDialog(this)==DialogResult.OK?t.Text:null;
  }
 }
 async void EnterPath(){string p=Ask("输入目录路径",s.Path);if(!string.IsNullOrWhiteSpace(p))await LoadPath(p.Trim().Trim('"'));}
 async void Browse(){using(var d=new FolderBrowserDialog{Description="选择线路或无读事件目录",SelectedPath=s.Path,ShowNewFolderButton=false})if(d.ShowDialog(this)==DialogResult.OK)await LoadPath(d.SelectedPath);}
 async void RefreshData(){if(s.Path!="")await LoadPath(s.Path);else Browse();}
 string Scope()=>s.Path+" 时间/目录="+s.Query+" 状态="+(s.State<0?"全部":States[s.State])+" 分类="+(s.Category<0?"全部":Cats[s.Category])+" 仅异常="+s.Errors;
 void ExportCsv(){
  if(all.Count==0||!Flush())return;
  using(var d=new FolderBrowserDialog{Description="选择源目录以外的导出位置"}){
   if(d.ShowDialog(this)!=DialogResult.OK)return;
   try{
    if((d.SelectedPath.TrimEnd('\\')+"\\").StartsWith(s.Path.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)){Warn("请在源目录以外保存。");return;}
    Filter(false);Warn("已导出三份 CSV 文件至\n"+Export(d.SelectedPath,rows,Scope()));
   }catch(Exception ex){Warn("导出失败："+ex.Message);}
  }
 }
 void HelpInfo()=>Warn("ScanInsight   1.8    |    本地离线版\n\nCtrl+O 打开目录，Ctrl+L 输入路径，F5 刷新。\n双击照片查看原图，滚轮缩放，拖动平移。点击 ☆ 选择一张典型照片，再点另一张的 ☆ 即可替换。\n右键照片配置序号方位，点击文件名填写单图备注。\n时间搜索支持目录名、日期及时间片段。在多图页为每件包裹选择一个原因和一张典型照片即可完成。\n点“选入报告”优先展示本件。全目录完成后可导出精简或详细 PDF。点击保存状态查看历史。F11 全屏，Esc 返回。\n默认亮度 145%，还原为 100%。目视清晰不代表成功解码。\n记录位置："+Store.Base);
 protected override void OnMouseDown(MouseEventArgs e){
  base.OnMouseDown(e);if(busy)return;ActiveControl=null;
  var p=PointToClientLogical();var hit=hits.LastOrDefault(h=>h.r.Contains(p));
  if(e.Button==MouseButtons.Right){if(hit.pic>=0&&hit.fn!=null)LabelPhoto(hit.pic);return;}
  if(hit.fn==null)return;
  if(hit.pic>=0&&e.Clicks==2){if(single)Grid();else Open(hit.pic);return;}
  if(single&&hit.pic>=0){start=p;dragging=true;Capture=true;}
  hit.fn();Invalidate();
 }
 protected override void OnMouseMove(MouseEventArgs e){
  base.OnMouseMove(e);var p=PointToClientLogical();
  if(dragging){panX+=p.X-start.X;panY+=p.Y-start.Y;start=p;Invalidate();return;}
  if(slider>0){Slide(p.X);return;}
  var h=hits.LastOrDefault(t=>t.r.Contains(p));Cursor=h.fn==null?Cursors.Default:Cursors.Hand;
  if(h.tip!=hover){hover=h.tip;tips.SetToolTip(this,hover);}
 }
 protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);dragging=false;slider=0;Capture=false;}
 protected override void OnMouseWheel(MouseEventArgs e){
  if(busy)return;var p=PointToClientLogical();int n=Math.Sign(e.Delta);
  if(p.X<L){top=Math.Max(0,Math.Min(rows.Count-visible,top-n*3));LoadIcons();}
  else if(area.Contains(p)&&cur!=null&&!stats){
   if(single)Zoom(n>0?1.2f:1/1.2f,p.X,p.Y);
   else {int next=Math.Max(0,Math.Min((cur.Pics.Count+2)/3-3,offset-n));if(next!=offset){offset=next;images=LoadThumbs(cur,++batch);}}
  }
  Invalidate();
 }
 protected override bool ProcessCmdKey(ref Message m,Keys key){
  if(reporting!=null&&key==Keys.Escape){reporting.Cancel();return true;}
  if(busy)return base.ProcessCmdKey(ref m,key);
  if(key==Keys.Escape){ActiveControl=null;if(stats)stats=false;else if(single)Grid();else if(full)ToggleFull();Invalidate();return true;}
  if(key==Keys.F11){ToggleFull();return true;}
  if(key==Keys.F5){RefreshData();return true;}
  if(key==(Keys.Control|Keys.O)){Browse();return true;}
  if(key==(Keys.Control|Keys.L)){EnterPath();return true;}
  if(cur!=null&&!note.Focused&&!query.Focused&&!stats){
   switch(key){case Keys.Up:StepEvent(-1);return true;case Keys.Down:StepEvent(1);return true;case Keys.Left:Open(index-1);return true;case Keys.Right:Open(index+1);return true;case Keys.Enter:Finish(3);return true;}
  }
  return base.ProcessCmdKey(ref m,key);
 }
 void ToggleFull(){full=!full;WindowState=FormWindowState.Normal;FormBorderStyle=full?FormBorderStyle.None:FormBorderStyle.Sizable;WindowState=FormWindowState.Maximized;}
 [STAThread] static void Main(string[] args){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
  Application.ThreadException+=(o,e)=>MessageBox.Show(e.Exception.Message,"ScanInsight");
  using(var c=new Client()){
   bool test=args.Length==2&&args[0]=="--check";
   if(test){c.ShowInTaskbar=false;c.Opacity=0;c.WindowState=FormWindowState.Normal;c.Shown+=async(o,e)=>await c.Check(args[1]);}
   else c.Shown+=async(o,e)=>await c.Start(args.FirstOrDefault());
   Application.Run(c);
  }
 }
}

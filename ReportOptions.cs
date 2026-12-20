using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

sealed class ReportOptions {
 public bool Detailed,AutoOnly,DefaultOrder;
 public bool HideZero=true,Csv=true;
 public int Limit=4;
 public string[] Analysis=new string[Store.Cats.Length],Advice=new string[Store.Cats.Length];
 public static readonly int[] Limits={2,4,6,9,0};
 public static readonly string[] Suggestions={
  "核对当前码制、解码参数和对应时刻的读码日志，选取样件进行复测。",
  "检查贴单平整度和条码打印完整性，避免贴在包装接缝或易起皱处。",
  "检查面单折叠和遮挡情况，避免胶带、打包带或折边覆盖条码。",
  "对照原图和现场日志复核未能判定的样件，记录还需补充的证据。",
  "检查覆膜与胶带的反光情况，结合现场样件验证补光角度。",
  "核对相邻帧中的条码位置，结合运行速度和触发记录复测图像连续性。",
  "检查面单打印质量及运输过程中的污染、磨损，复核受损面单的处理流程。"
 };
 public IEnumerable<int> Order(List<Entry> list){
  var ids=Store.ReasonOrder.AsEnumerable();
  return DefaultOrder?ids:ids.OrderByDescending(k=>list.Count(e=>e.Cat==k));
 }
 // Pick the midpoint of each equal-sized interval in the chronological list.
 static IEnumerable<Entry> Spread(List<Entry> pool,int n){
  for(int i=0;i<n;i++)yield return pool[(int)((2L*i+1)*pool.Count/(2L*n))];
 }
 public List<Entry> Pick(List<Entry> group){
  if(Detailed||Limit==0||group.Count<=Limit)return group;
  if(AutoOnly)return Spread(group,Limit).ToList();
  var chosen=group.Where(e=>e.Featured).Take(Limit).ToList();
  chosen.AddRange(Spread(group.Where(e=>!e.Featured).ToList(),Limit-chosen.Count));
  return chosen.OrderBy(e=>e.When()=="时间未知").ThenBy(e=>e.Id,StringComparer.Ordinal).ToList();
 }
 public int PerPage=>Detailed?2:Limit==0?9:Limit;
 public int TotalPhotos(List<Entry> list)=>list.GroupBy(e=>e.Cat).Sum(g=>Detailed||Limit==0?g.Count():Math.Min(g.Count(),Limit));
 public static string DefaultAnalysis(int k,List<Entry> group){
  var tags=group.SelectMany(e=>e.Tags).GroupBy(t=>t).OrderByDescending(t=>t.Count()).ToArray();
  if(tags.Length>0)return "该类记录中最常见的现象标签为“"+tags[0].Key+"”，共 "+tags[0].Count()+" 件。";
  return "本类共 "+group.Count+" 件，人工判定为“"+Store.Cats[k]+"”。";
 }
}

sealed class ReportDialog:Form {
 readonly ReportOptions opt;
 readonly List<Entry> entries;
 readonly int[] ids;
 readonly Panel settings=new Panel(),editor=new Panel();
 readonly Label estimate=new Label(),note=new Label(),analysisCount=new Label(),adviceCount=new Label(),categoryInfo=new Label();
 readonly TextBox analysis=new TextBox(),advice=new TextBox();
 readonly Dictionary<Control,Rectangle> layout=new Dictionary<Control,Rectangle>();
 readonly Dictionary<Control,int> sizes=new Dictionary<Control,int>();
 readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
 readonly List<Action> refresh=new List<Action>();
 readonly List<Control> sortRow=new List<Control>();
 readonly List<Control> briefOnly=new List<Control>(),sampleOnly=new List<Control>();
 readonly List<Button> categories=new List<Button>();
 readonly Color accent=Color.FromArgb(80,226,196),panel=Color.FromArgb(33,41,52),muted=Color.FromArgb(167,181,198),edge=Color.FromArgb(49,60,74),selected=Color.FromArgb(24,57,58);
 Button basicTab,editTab,restore,save,cancel;
 Panel underline,bar;
 int last=-1;
 bool loading,editing,ready;
 const int BaseWidth=940,BaseHeight=624;
 T Put<T>(Control host,T control,int x,int y,int w,int h,int size=16) where T:Control{
  layout[control]=new Rectangle(x,y,w,h);sizes[control]=size;
  host.Controls.Add(control);return control;
 }
 Label LabelAt(Control host,string text,int x,int y,int w,int h,int size=16,Label label=null,bool right=false){
  label=label??new Label();label.Text=text;label.ForeColor=muted;label.UseMnemonic=false;
  label.TextAlign=right?ContentAlignment.MiddleRight:ContentAlignment.MiddleLeft;
  return Put(host,label,x,y,w,h,size);
 }
 Button ButtonAt(Control host,string name,string title,int x,int y,int w,int h,Action click,int size=16){
  var b=new Button{Name=name,Text=title,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,BackColor=panel,ForeColor=ForeColor,UseMnemonic=false};
  b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=edge;
  b.Click+=(o,e)=>click();return Put(host,b,x,y,w,h,size);
 }
 void SelectStyle(Button b,bool active){
  b.BackColor=active?selected:panel;b.ForeColor=active?accent:ForeColor;
  b.FlatAppearance.BorderSize=active?1:0;b.FlatAppearance.BorderColor=accent;
  b.FlatAppearance.MouseOverBackColor=active?selected:edge;
 }
 void Group(string id,string title,int y,string[] choices,Func<int> get,Action<int> set,List<Control> visibility=null){
  var label=LabelAt(settings,title,0,y,150,46,17);label.ForeColor=ForeColor;
  visibility?.Add(label);
  const int start=158,gap=10;
  int step=(BaseWidth-80-start+gap)/choices.Length;
  for(int i=0;i<choices.Length;i++){
   int j=i;
   var button=ButtonAt(settings,id+i,choices[i],start+step*i,y,step-gap,46,()=>{set(j);UpdateView();});
   refresh.Add(()=>SelectStyle(button,get()==j));visibility?.Add(button);
  }
 }
 void Flag(string name,string text,int x,int width,Func<bool> get,Action<bool> set){
  var box=Put(settings,new CheckBox{Name=name,Text=text,AutoSize=false,Checked=get(),Cursor=Cursors.Hand},x,373,width,40);
  box.CheckedChanged+=(o,e)=>set(box.Checked);
 }
 void EditorBox(TextBox t,int top,string name){
  var frame=Put(editor,new Panel{BackColor=panel},268,top,592,119);
  t.Name=name;t.Multiline=true;t.BackColor=panel;t.ForeColor=ForeColor;t.BorderStyle=BorderStyle.None;
  t.MaxLength=115;t.ScrollBars=ScrollBars.Vertical;t.AcceptsReturn=true;
  Put(frame,t,14,11,566,97,16);
  t.TextChanged+=(o,e)=>{
   if(!loading){
    if(t==analysis)opt.Analysis[last]=t.Text;else opt.Advice[last]=t.Text;
   }
   (t==analysis?analysisCount:adviceCount).Text=t.TextLength+" / 115";
  };
 }
 public ReportDialog(List<Entry> list,ReportOptions settingsValue){
  opt=settingsValue;entries=list;ids=Store.ReasonOrder.Where(k=>list.Any(e=>e.Cat==k)).ToArray();
  Text="ScanInsight    导出 PDF 报告";AutoScaleMode=AutoScaleMode.None;
  BackColor=Color.FromArgb(20,25,32);ForeColor=Color.FromArgb(235,240,245);
  StartPosition=FormStartPosition.CenterParent;MinimizeBox=false;ShowIcon=false;DoubleBuffered=true;
  var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
  float scale;
  using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=Math.Max(1,Math.Min(1.6f,g.DpiX/96f));
  MinimumSize=new Size(Math.Min(860,screen.Width-16),Math.Min(580,screen.Height-16));
  ClientSize=new Size(Math.Min(screen.Width-42,(int)(BaseWidth*scale)),Math.Min(screen.Height-72,(int)(BaseHeight*scale)));
  basicTab=ButtonAt(this,"basic","导出设置",40,14,122,55,()=>Tab(false),19);
  editTab=ButtonAt(this,"edit","分类说明",184,14,122,55,()=>Tab(true),19);
  LabelAt(this,list.Count+" 件包裹     "+ids.Length+" 个分类",420,14,480,55,16,null,true);
  Put(this,new Panel{BackColor=edge},0,71,940,1);
  underline=Put(this,new Panel{BackColor=accent},40,69,122,3);
  Put(this,settings,40,91,860,439);
  Put(this,editor,40,91,860,439);
  Group("mode","报告类型",10,new[]{"精简报告","详细报告"},()=>opt.Detailed?1:0,i=>opt.Detailed=i==1);
  LabelAt(settings,"",158,61,702,33,15,note);
  Group("count","每类照片",115,new[]{"2 张","4 张","6 张","9 张","全部"},()=>Array.IndexOf(ReportOptions.Limits,opt.Limit),i=>opt.Limit=ReportOptions.Limits[i],briefOnly);
  Group("sample","案例选择",179,new[]{"精选优先，自动补足","按时间均匀抽取"},()=>opt.AutoOnly?1:0,i=>opt.AutoOnly=i==1,sampleOnly);
  Group("sort","分类排序",243,new[]{"按件数降序","默认顺序"},()=>opt.DefaultOrder?1:0,i=>opt.DefaultOrder=i==1,sortRow);
  Put(settings,new Panel{BackColor=edge},0,327,860,1);
  LabelAt(settings,"其他选项",0,373,150,40,17).ForeColor=ForeColor;
  Flag("zero","隐藏 0 件分类",158,305,()=>opt.HideZero,v=>opt.HideZero=v);
  Flag("csv","同时导出全量 CSV 明细",514,346,()=>opt.Csv,v=>opt.Csv=v);
  LabelAt(editor,"无读原因",0,2,230,38,17).ForeColor=ForeColor;
  for(int i=0;i<ids.Length;i++){
   int k=ids[i];
   var b=ButtonAt(editor,"reason"+k,Store.Cats[k],0,49+i*52,229,45,()=>ShowReason(k));
   categories.Add(b);
  }
  Put(editor,new Panel{BackColor=edge},247,6,1,410);
  LabelAt(editor,"原因分析",268,3,180,38,17).ForeColor=ForeColor;
  LabelAt(editor,"",680,3,180,38,14,analysisCount,true);
  EditorBox(analysis,49,"analysis");
  LabelAt(editor,"改善建议",268,186,180,38,17).ForeColor=ForeColor;
  LabelAt(editor,"",680,186,180,38,14,adviceCount,true);
  EditorBox(advice,231,"advice");
  LabelAt(editor,"",268,377,380,40,15,categoryInfo);
  restore=ButtonAt(editor,"restore","恢复本类建议稿",677,377,183,40,()=>{
   opt.Analysis[last]=opt.Advice[last]=null;ShowReason(last);
  },15);
  bar=Put(this,new Panel{BackColor=Color.FromArgb(26,33,42)},0,540,940,84);
  LabelAt(bar,"",40,19,480,46,17,estimate).ForeColor=accent;
  cancel=ButtonAt(bar,"cancel","取消",585,19,110,46,()=>DialogResult=DialogResult.Cancel);
  cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
  save=ButtonAt(bar,"save","选择保存位置",711,19,189,46,Confirm,17);
  save.BackColor=accent;save.ForeColor=BackColor;save.FlatAppearance.MouseOverBackColor=Color.FromArgb(128,239,218);
  ShowReason(ids[0]);ready=true;UpdateView();Arrange();
 }
 void Confirm(){
  if(!opt.Detailed&&!opt.AutoOnly&&opt.Limit>0&&entries.Where(a=>a.Featured).GroupBy(a=>a.Cat).Any(g=>g.Count()>opt.Limit)){
   if(MessageBox.Show(this,"部分分类的精选数量超过上限。将按时间顺序保留最早的 "+opt.Limit+" 张。继续导出吗？","精选数量超限",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
  }
  DialogResult=DialogResult.OK;
 }
 void ShowReason(int k){
  loading=true;last=k;
  var group=entries.Where(e=>e.Cat==k).ToList();
  for(int i=0;i<ids.Length;i++)SelectStyle(categories[i],ids[i]==last);
  categoryInfo.Text="本类 "+group.Count+" 件，已精选 "+group.Count(e=>e.Featured)+" 件";
  analysis.Text=opt.Analysis[k]??ReportOptions.DefaultAnalysis(k,group);
  advice.Text=opt.Advice[k]??ReportOptions.Suggestions[k];
  analysisCount.Text=analysis.TextLength+" / 115";adviceCount.Text=advice.TextLength+" / 115";
  loading=false;
 }
 void Tab(bool edit){
  editing=edit&&!opt.Detailed;settings.Visible=!editing;editor.Visible=editing;editTab.Visible=!opt.Detailed;
  foreach(var b in new[]{basicTab,editTab}){
   b.BackColor=BackColor;b.ForeColor=(editing?editTab:basicTab)==b?accent:muted;
  }
  layout[underline]=new Rectangle(editing?184:40,69,122,3);Arrange();
 }
 void UpdateView(){
  foreach(var update in refresh)update();
  foreach(var c in briefOnly)c.Visible=!opt.Detailed;
  foreach(var c in sampleOnly)c.Visible=!opt.Detailed&&opt.Limit!=0;
  bool noSampling=opt.Detailed||opt.Limit==0;
  foreach(Control c in settings.Controls){
   var r=layout[c];
   if(sortRow.Contains(c))r.Y=opt.Detailed?115:noSampling?179:243;
   else if(c is CheckBox||c is Label&&r.X==0&&r.Height==40)r.Y=opt.Detailed?245:noSampling?309:373;
   else if(c is Panel)r.Y=opt.Detailed?199:noSampling?263:327;
   layout[c]=r;
  }
  int pages=1+entries.GroupBy(e=>e.Cat).Sum(g=>!opt.Detailed&&opt.Limit>0?1:(g.Count()+opt.PerPage-1)/opt.PerPage);
  estimate.Text=(opt.Detailed?"预计至少 ":"预计 ")+pages+" 页     展示 "+opt.TotalPhotos(entries)+" 张照片";
  note.Text=opt.Detailed?"逐件展示典型照片和原始备注，每页最多两件。":
   opt.Limit==0?"按分类展示全部典型照片，每页最多九张。":"每类一页。可在「分类说明」中编辑原因分析和改善建议。";
  Tab(editing);
 }
 void Arrange(){
  if(!ready||ClientSize.Height<1||ClientSize.Width<1)return;
  float sx=ClientSize.Width/(float)BaseWidth,sy=ClientSize.Height/(float)BaseHeight;
  float unit=Math.Min(sx,sy);
  SuspendLayout();
  foreach(var pair in layout){
   var c=pair.Key;var r=pair.Value;
   int px=Math.Max(12,(int)Math.Round(sizes[c]*unit));
   if(!fonts.TryGetValue(px,out var f))fonts[px]=f=new Font("Microsoft YaHei UI",px,FontStyle.Regular,GraphicsUnit.Pixel);
   if(c.Font!=f)c.Font=f;
   c.SetBounds((int)Math.Round(r.X*sx),(int)Math.Round(r.Y*sy),Math.Max(1,(int)Math.Round(r.Width*sx)),Math.Max(1,(int)Math.Round(r.Height*sy)));
  }
  ResumeLayout(false);
 }
 protected override void OnResize(EventArgs e){base.OnResize(e);Arrange();}
 protected override void Dispose(bool disposing){
  ready=false;base.Dispose(disposing);
  if(disposing){foreach(var f in fonts.Values)f.Dispose();fonts.Clear();}
 }
}

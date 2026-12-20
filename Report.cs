using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Globalization;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Streaming A4 writer. Page content and one JPEG are held at a time.
// The subset keeps the original glyph IDs. ToUnicode maps CIDs to searchable text.
sealed class Report {
 const string Ink="0.08 0.16 0.24",Muted="0.28 0.37 0.45",Teal="0.00 0.43 0.38",Pale="0.92 0.96 0.96",Line="0.85 0.89 0.91";
 const int Height=842;
 readonly Stream output;
 readonly string title;
 readonly ReportOptions options;
 readonly DateTime created=DateTime.Now;
 readonly List<long> offsets=new List<long>{0,0,0,0};
 readonly List<int> pages=new List<int>(),images=new List<int>();
 readonly StringBuilder content=new StringBuilder();
 readonly GlyphTypeface face;
 readonly Dictionary<int,int> cid=new Dictionary<int,int>();
 readonly List<ushort> glyphs=new List<ushort>{0};
 readonly List<int> widths=new List<int>{1000};
 readonly List<string> unicode=new List<string>{""},characters=new List<string>{""};
 Report(Stream stream,string name,ReportOptions settings){
  output=stream;title=name;options=settings;
  if(!new Typeface("Microsoft YaHei").TryGetGlyphTypeface(out face))
   throw new IOException("找不到微软雅黑字体，请安装 Windows 中文字体。");
  Raw("%PDF-1.7\n");
 }
 static string N(double n)=>n.ToString("0.###",CultureInfo.InvariantCulture);
 void Raw(string text){var bytes=Encoding.ASCII.GetBytes(text);output.Write(bytes,0,bytes.Length);}
 int Obj(string value,int id=0,byte[] bytes=null){
  if(id==0){id=offsets.Count;offsets.Add(0);}
  offsets[id]=output.Position;Raw(id+" 0 obj\n");
  if(bytes==null)Raw(value);
  else{Raw("<< "+value+" /Length "+bytes.Length+" >>\nstream\n");output.Write(bytes,0,bytes.Length);Raw("\nendstream");}
  Raw("\nendobj\n");return id;
 }
 int Code(int cp){
  if(cid.TryGetValue(cp,out int code))return code;
  if(!face.CharacterToGlyphMap.TryGetValue(cp,out ushort gid))gid=face.CharacterToGlyphMap[0x25A1];
  code=glyphs.Count;
  if(code>65535)throw new IOException("报告字符种类过多，请分批导出。");
  cid.Add(cp,code);glyphs.Add(gid);widths.Add((int)Math.Round(face.AdvanceWidths[gid]*1000));
  characters.Add(char.ConvertFromUtf32(cp));
  unicode.Add(BitConverter.ToString(Encoding.BigEndianUnicode.GetBytes(characters[code])).Replace("-",""));
  return code;
 }
 IEnumerable<int> Codes(string text){
  for(int i=0;i<text.Length;i++){
   int cp=char.ConvertToUtf32(text,i);
   if(cp>65535)i++;
   yield return Code(cp<32?32:cp);
  }
 }
 void EmbedFont(){
  var rights=face.EmbeddingRights;
  if(rights.ToString().Contains("Restricted")||rights.ToString().Contains("NoSubsetting")||rights.ToString().Contains("BitmapsOnly"))
   throw new IOException("当前字体不支持嵌入子集。");
  byte[] subset=face.ComputeSubset(glyphs.Distinct().ToArray());
  int file=Obj("/Length1 "+subset.Length,0,subset);
  var map=new byte[glyphs.Count*2];
  for(int i=0;i<glyphs.Count;i++){map[i*2]=(byte)(glyphs[i]>>8);map[i*2+1]=(byte)glyphs[i];}
  int mapping=Obj("",0,map);
  const string font="/SCNINS+MicrosoftYaHei";
  int fd=Obj("<< /Type /FontDescriptor /FontName "+font+" /Flags 4 /FontBBox [-1100 -500 2100 1400] /ItalicAngle 0 /Ascent 1060 /Descent -260 /CapHeight 760 /StemV 85 /FontFile2 "+file+" 0 R >>");
  int desc=Obj("<< /Type /Font /Subtype /CIDFontType2 /BaseFont "+font+" /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor "+fd+" 0 R /CIDToGIDMap "+mapping+" 0 R /W [0 ["+string.Join(" ",widths)+"]] >>");
  var cm=new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /ScanUnicode def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
  for(int j=1;j<unicode.Count;j+=100){
   int count=Math.Min(100,unicode.Count-j);cm.Append(count+" beginbfchar\n");
   for(int i=j;i<j+count;i++)cm.Append("<"+i.ToString("X4")+"> <"+unicode[i]+">\n");
   cm.Append("endbfchar\n");
  }
  cm.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend");
  int u=Obj("",0,Encoding.ASCII.GetBytes(cm.ToString()));
  Obj("<< /Type /Font /Subtype /Type0 /BaseFont "+font+" /Encoding /Identity-H /DescendantFonts ["+desc+" 0 R] /ToUnicode "+u+" 0 R >>",3);
 }
 void Rect(double x,double top,double w,double h,string color){
  content.Append(color+" rg "+N(x)+" "+N(Height-top-h)+" "+N(w)+" "+N(h)+" re f\n");
 }
 void Text(string value,double x,double y,double size,string color=Ink,double max=515,bool right=false,bool bold=false){
  var codes=Codes(value).ToList();double w=codes.Sum(i=>widths[i])*size/1000;
  if(w>max){
   int dot=Code('…');double used=widths[dot]*size/1000;int k=0;
   while(k<codes.Count&&used+widths[codes[k]]*size/1000<=max)used+=widths[codes[k++]]*size/1000;
   codes=codes.Take(k).Concat(new[]{dot}).ToList();w=used;
  }
  content.Append("q "+color+" rg "+color+" RG BT /F "+N(size)+" Tf "+(bold?"2 Tr "+N(size*.026)+" w ":"")+N(right?x-w:x)+" "+N(Height-y)+" Td <");
  foreach(int i in codes)content.Append(i.ToString("X4"));
  content.Append("> Tj ET Q\n");
 }
 List<string> Wrap(string value,int width,int size){
  var lines=new List<string>();
  foreach(string line in value.Replace("\r","").Split('\n')){
   var row=new StringBuilder();double w=0;
   foreach(int i in Codes(line)){
    double advance=widths[i]*size/1000.0;
    if(w+advance>width){lines.Add(row.ToString());row.Clear();w=0;}
    row.Append(characters[i]);
    w+=advance;
   }
   lines.Add(row.ToString());
  }
  return lines;
 }
 void Header(string section){
  Rect(40,34,5,15,Teal);Text("ScanInsight",52,46,13,Teal,100,false,true);
  Text(section,154,46,10,Muted,165);Text(title,555,46,10,Muted,225,true);Rect(40,61,515,1,Line);
 }
 void EndPage(){
  Rect(40,790,515,1,Line);
  Text("内部使用     "+created.ToString("yyyy-MM-dd HH:mm"),40,811,9,Muted);
  Text("第 "+(pages.Count+1)+" 页",555,811,9,Muted,110,true);
  int data=Obj("",0,Encoding.ASCII.GetBytes(content.ToString()));
  string refs=string.Join(" ",images.Select(i=>"/P"+i+" "+i+" 0 R"));
  pages.Add(Obj("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F 3 0 R >> /XObject << "+refs+" >> >> /Contents "+data+" 0 R >>"));
  images.Clear();content.Clear();
 }
 void Finish(){
  EmbedFont();
  Obj("<< /Type /Catalog /Pages 2 0 R >>",1);
  Obj("<< /Type /Pages /Count "+pages.Count+" /Kids ["+string.Join(" ",pages.Select(i=>i+" 0 R"))+"] >>",2);
  long start=output.Position;Raw("xref\n0 "+offsets.Count+"\n0000000000 65535 f \n");
  foreach(long pos in offsets.Skip(1))Raw(pos.ToString("D10")+" 00000 n \n");
  Raw("trailer\n<< /Size "+offsets.Count+" /Root 1 0 R >>\nstartxref\n"+start+"\n%%EOF\n");
 }
 void Summary(List<Entry> entries){
  Header(options.Detailed?"详细报告":"精简报告");
  Text("六面扫无读分析报告",40,112,27,Ink,515,false,true);
  var times=entries.Select(e=>e.When()).Where(t=>t!="时间未知").OrderBy(t=>t).ToArray();
  Text(times.Length==0?"事件时间未知":"事件时间    "+times.First()+"  至  "+times.Last(),40,141,11,Muted);
  Rect(40,169,515,87,Pale);
  int[] counts={entries.Count,entries.Sum(e=>e.Pics.Count),entries.Select(e=>e.Cat).Distinct().Count()};
  for(int i=0;i<3;i++){
   int x=58+173*i;
   Text(new[]{"无读包裹数","原始照片数","涉及原因数"}[i],x,195,11,Muted);
   Text(counts[i].ToString("N0"),x,235,25,Teal,145,false,true);
  }
  Text("无读原因分布",40,305,17,Ink,350,false,true);
  Text("按包裹计数",555,305,10,Muted,160,true);
  Rect(40,325,515,30,Ink);
  Text("包裹无读原因",53,345,10,"1 1 1");Text("件数",465,345,10,"1 1 1",90,true);Text("占比",542,345,10,"1 1 1",70,true);
  int y=384;
  foreach(int k in options.Order(entries)){
   int n=entries.Count(e=>e.Cat==k);
   if(n==0&&options.HideZero)continue;
   double share=(double)n/entries.Count;
   Text(Store.Cats[k],53,y,11);Rect(195,y-9,190,8,Pale);Rect(195,y-9,190*share,8,Teal);
   Text(n.ToString(),465,y,11,Ink,70,true);Text((share*100).ToString("0.0")+"%",542,y,11,Ink,70,true);
   Rect(40,y+15,515,.6,Line);y+=43;
  }
  Text("合计",53,y,12,Ink,100,false,true);Text(entries.Count.ToString(),465,y,12,Ink,70,true,true);Text("100%",542,y,12,Ink,70,true,true);
  var leading=entries.GroupBy(e=>e.Cat).OrderByDescending(g=>g.Count()).First();
  int ties=entries.GroupBy(e=>e.Cat).Count(g=>g.Count()==leading.Count());
  string main=ties>1?ties+" 类原因并列最多，每类 "+leading.Count()+" 件":"数量最多的是“"+Store.Cats[leading.Key]+"”，共 "+leading.Count()+" 件";
  Text(main+"，占比 "+N(Math.Round(100.0*leading.Count()/entries.Count,1))+"%。",40,y+42,12,Teal,515,false,true);
  Text("每件只计一个原因，占比按全部无读包裹计算。本报告展示 "+options.TotalPhotos(entries)+" 张典型照片。",40,754,10,Muted);
  Text("本报告仅反映照片中的可见情况，不能据此计算整线读码率或确认设备故障。",40,771,10,Muted);
  EndPage();
 }

 void Photo(Entry e,int y,int x=40,int width=316,int height=214){
  string path=Path.Combine(e.Dir,e.Typical);
  try{
   using(var bmp=Pic.Decode(path,1320))
   using(var buffer=new MemoryStream()){
    bmp.Save(buffer,ImageFormat.Jpeg);
    int id=Obj("/Type /XObject /Subtype /Image /Width "+bmp.Width+" /Height "+bmp.Height+" /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode",0,buffer.ToArray());
    images.Add(id);
    double scale=Math.Min((double)width/bmp.Width,(double)height/bmp.Height);
    double w=bmp.Width*scale,h=bmp.Height*scale;
    Rect(x,y,width,height,"0.055 0.07 0.085");
    content.Append("q "+N(w)+" 0 0 "+N(h)+" "+N(x+(width-w)/2)+" "+N(Height-y-(height+h)/2)+" cm /P"+id+" Do Q\n");
   }
  }catch(Exception ex){throw new IOException("典型照片读取失败，请检查 "+e.Id+" / "+e.Typical,ex);}
 }
 void Explanation(string label,string value,int y){
  if(string.IsNullOrWhiteSpace(value))return;
  Text(label,40,y,11,Teal,75,false,true);
  var lines=Wrap(string.Join(" ",value.Split(new[]{'\r','\n','\t'},StringSplitOptions.RemoveEmptyEntries)),433,10);
  for(int i=0;i<lines.Count;i++)Text(lines[i],120,y+i*16,10,Ink,435);
 }
 void Brief(List<Entry> entries,IProgress<int> progress,CancellationToken token){
  int done=0,section=0;
  foreach(int k in options.Order(entries)){
   var group=entries.Where(e=>e.Cat==k).ToList();
   if(group.Count==0)continue;
   section++;
   var picks=options.Pick(group);
   for(int start=0;start<picks.Count;start+=options.PerPage){
    Header("典型案例    /    精简报告");
    Text(section.ToString("00")+"    "+Store.Cats[k],40,103,21,Ink,320,false,true);
    Text(group.Count+" 件     "+(100.0*group.Count/entries.Count).ToString("0.0")+"%",555,102,14,Teal,168,true,true);
    int n=Math.Min(options.PerPage,picks.Count-start);
    string method=options.Limit==0||group.Count<=options.Limit?"全部案例":options.AutoOnly?"均匀抽取":"精选优先";
    Text(method+"     展示 "+(start+1)+"–"+(start+n)+" / "+picks.Count+" 张",40,131,10,Muted);
    int cols=n<=2?1:n<=6?2:3,rows=(n+cols-1)/cols;
    int cellW=525/cols,cellH=485/rows;
    for(int i=0;i<n;i++){
     token.ThrowIfCancellationRequested();
     var e=picks[start+i];int x=40+i%cols*cellW,y=148+i/cols*cellH;
     Photo(e,y,x,cellW-10,cellH-32);
     bool selected=e.Featured&&!options.AutoOnly;
     Text((selected?"精选  ":"")+e.Id,x,y+cellH-15,cols==3?9:10,selected?Teal:Muted,cellW-10);
     progress?.Report(++done);
    }
    Rect(40,638,515,1,Line);
    Explanation("原因分析",options.Analysis[k]??ReportOptions.DefaultAnalysis(k,group),662);
    Explanation("改善建议",options.Advice[k]??ReportOptions.Suggestions[k],725);
    EndPage();
   }
  }
 }
 void Details(List<Entry> entries,IProgress<int> progress,CancellationToken token){
  int done=0;
  foreach(int k in options.Order(entries)){
   var group=entries.Where(e=>e.Cat==k).ToList();
   for(int start=0;start<group.Count;start+=2){
    Header("典型照片与判定依据");
    Text(Store.Cats[k],40,102,21,Ink,360,false,true);
    Text("本类共 "+group.Count+" 件",555,101,11,Teal,150,true);
    var overflow=new List<(Entry e,List<string> lines)>();
    for(int j=0;j<2&&start+j<group.Count;j++){
     token.ThrowIfCancellationRequested();
     var e=group[start+j];var pic=e.Pics.Single(p=>p.Name==e.Typical);
     int y=129+j*326;
     Rect(40,y,515,31,Pale);
     Text((start+j+1).ToString("00")+"    "+e.When(),50,y+21,11,Teal,295,false,true);
     Text("目录  "+e.Id,545,y+21,10,Ink,215,true);
     Photo(e,y+43);
     Text("原始照片   "+e.Pics.Count+" 张",372,y+55,11,Ink,183,false,true);
     string notes="现象     "+(e.Tags.Count==0?"未填写":string.Join("、",e.Tags))+
      "\n分析备注     "+(string.IsNullOrWhiteSpace(e.Note)?"未填写":e.Note);
     if(!string.IsNullOrWhiteSpace(pic.Note))notes+="\n单图备注     "+pic.Note;
     var info=Wrap(notes,181,10);
     bool more=info.Count>10||Wrap("目录  "+e.Id,215,10).Count>1||Wrap("典型照片    "+e.Typical,515,10).Count>1;
     for(int n=0;n<Math.Min(more?9:10,info.Count);n++)Text(info[n],372,y+80+n*18,10,Ink,183);
     if(more){
      Text("完整记录见后续附页",372,y+246,10,Teal);
      overflow.Add((e,Wrap("事件目录   "+e.Id+"\n典型照片   "+e.Typical+"\n"+notes,506,11)));
     }
     Text("典型照片    "+e.Typical,40,y+279,10,Muted,515);
     Rect(40,y+299,515,.7,Line);progress?.Report(++done);
    }
    EndPage();
    foreach(var item in overflow){
     for(int p=0;p<item.lines.Count;p+=32){
      token.ThrowIfCancellationRequested();
      Header("完整记录附页");Text(item.e.Reason()+"    "+item.e.When(),40,104,16,Ink,515,false,true);
      Text(item.e.Id,40,129,10,Muted);
      for(int n=0;n<32&&p+n<item.lines.Count;n++)Text(item.lines[p+n],40,165+n*19,11);
      EndPage();
     }
    }
   }
  }
 }
 public static bool Ready(Entry e)=>e.State==3&&e.Cat>=0&&e.Cat<Store.Cats.Length&&e.Pics.Any(p=>p.Name==e.Typical)&&e.Pics.All(p=>p.Error=="");
 static List<Entry> Snapshot(string root,List<Entry> expected){
  var current=Store.Scan(root);
  if(current.Count!=expected.Count||current.Where((e,i)=>!Ready(e)||e.Dir!=expected[i].Dir||
     e.Cat!=expected[i].Cat||e.Featured!=expected[i].Featured||e.Typical!=expected[i].Typical||
     e.Updated!=expected[i].Updated).Any())
   throw new IOException("目录或标记已变化，请按 F5 刷新并完成复核。");
  return current;
 }
 public static void Export(string root,List<Entry> expected,string path,IProgress<int> progress,CancellationToken token,ReportOptions settings=null){
  if(expected.Count==0||expected.Any(e=>!Ready(e)))throw new InvalidOperationException("请先完成全部包裹标记。");
  if(!path.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)||Path.GetFullPath(path).StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))
   throw new IOException("请将 PDF 保存到源照片目录以外。");
  var entries=Snapshot(root,expected);
  bool overwrite=File.Exists(path);
  string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    var report=new Report(file,new DirectoryInfo(root).Name,settings??new ReportOptions());
    report.Summary(entries);
    if(report.options.Detailed)report.Details(entries,progress,token);
    else report.Brief(entries,progress,token);
    report.Finish();
   }
   Snapshot(root,entries);
   token.ThrowIfCancellationRequested();
   if(overwrite)File.Replace(tmp,path,null);else File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
}

partial class Client {
 CancellationTokenSource reporting;
 string reportStatus="";
 async void ExportReport(){
  if(busy||!Flush())return;
  if(all.Count==0){Toast("请先打开照片目录");return;}
  var pending=all.Where(e=>!Report.Ready(e)).ToList();
  if(pending.Count>0){
   if(MessageBox.Show(this,"报告包含整个目录，不受筛选影响。\n还有 "+pending.Count+" 件未完成或待复核，是否定位到第一件？","导出 PDF 报告",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes){
    s.Category=s.State=-1;s.Errors=stats=false;query.Clear();Filter(false);SelectEntry(pending[0]);
   }
   return;
  }
  ReportOptions options;
  try{
   options=Store.ReadOptions(s.Path);
   using(var setup=new ReportDialog(all,options))if(setup.ShowDialog(this)!=DialogResult.OK)return;
  }catch(Exception ex){Warn("无法打开报告设置："+ex.Message);return;}
  string mode=options.Detailed?"详细报告":"精简报告";
  int photos=options.TotalPhotos(all);
  using(var dlg=new SaveFileDialog{Title="导出"+mode+"（共 "+all.Count+" 件，展示 "+photos+" 张）",Filter="PDF 报告 (*.pdf)|*.pdf",DefaultExt="pdf",OverwritePrompt=true,FileName=new DirectoryInfo(s.Path).Name+"_无读分析"+mode+"_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".pdf"}){
   if(dlg.ShowDialog(this)!=DialogResult.OK)return;
   var file=dlg.FileName;
   busy=true;note.Enabled=query.Enabled=false;
   reporting=new CancellationTokenSource();var token=reporting.Token;
   reportStatus="正在核对全部包裹…   Esc 取消";Invalidate();
   var progress=new Progress<int>(n=>{if(reporting!=null){reportStatus="正在导出 PDF    "+n+" / "+photos+" 张    Esc 取消";Invalidate();}});
   try{
    Store.Write(Store.ReportConfig(s.Path),options);
    await Task.Run(()=>Report.Export(s.Path,all,file,progress,token,options));
    string result="已导出"+mode+"，统计 "+all.Count+" 件，展示 "+photos+" 张。\n"+file;
    if(options.Csv){
     reportStatus="正在导出全量 CSV…";Invalidate();
     try{result+="\n\n全量 CSV 文件夹\n"+await Task.Run(()=>Store.Export(Path.GetDirectoryName(file),all,s.Path+" 全部事件"));}
     catch(Exception ex){result+="\n\nCSV 导出失败："+ex.Message;}
    }
    Warn(result);
   }catch(OperationCanceledException){Toast("已取消导出");}
   catch(Exception ex){Warn("无法导出报告。\n"+ex.Message);}
   finally{reporting.Dispose();reporting=null;busy=false;note.Enabled=query.Enabled=true;ActiveControl=null;Invalidate();}
  }
 }
}

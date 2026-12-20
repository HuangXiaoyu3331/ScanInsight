using System;
using System.Drawing;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
partial class Client{
 void Shot(string name){
  using(var img=new Bitmap(ClientSize.Width,ClientSize.Height)){
   using(var gr=Graphics.FromImage(img)){gr.Clear(BackColor);OnPaint(new PaintEventArgs(gr,ClientRectangle));}
   img.Save(Path.Combine(Store.Base,name+".png"));
  }
 }
 async Task Check(string path){
  Store.Base=Path.Combine(Path.GetTempPath(),"ScanInsight-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Store.Base);
  var report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"check.log");
  void Log(string line)=>File.AppendAllText(report,line+Environment.NewLine);
  try{
   File.WriteAllText(report,Store.Base+"\n");var sw=Stopwatch.StartNew();
   await LoadPath(path);Log("list ms "+sw.ElapsedMilliseconds+" "+all.Count+" "+all.Sum(d=>d.Pics.Count));
   await images;Log("first grid ms "+sw.ElapsedMilliseconds+" thumbs "+thumbs.Count);
   SelectEntry(all[1]);await images;await Task.Delay(250);Shot("grid");
   var parcel=cur;
   Star(2);Finish(3);if(cur!=parcel||cur.State==3)throw new Exception("missing reason");
   cur.Cat=1;Star(2);Finish(3);if(cur!=parcel||cur.State==3)throw new Exception("missing typical");
   Star(2);Star(7);message="";Shot("chosen");
   if(cur.Typical!=cur.Pics[7].Name||cur.Cat!=1)throw new Exception("replace");
   Finish(3);await images;
   await LoadPath(path);var saved=all[1];
   if(saved.State!=3||saved.Cat!=1||saved.Typical!=saved.Pics[7].Name||saved.Pics.Any(p=>p.Seen))throw new Exception("grid completion");
   Log("grid completion and restore OK");
   var dir=Store.Export(Store.Base,rows,Scope());Log(dir);
   if(File.ReadLines(Path.Combine(dir,"照片明细.csv")).Count(line=>line.Contains("\"是\""))!=1)throw new Exception("photo export");
   SelectEntry(saved);await images;await OpenPhoto(0);
   if(cur.State!=3||cur.Cat!=1||cur.Typical!=cur.Pics[7].Name)throw new Exception("view changed decision");
   Star(0);if(cur.State!=1||cur.Cat!=1||cur.Typical!=cur.Pics[0].Name)throw new Exception("reselect");
   Finish(3);await images;
   var legacy=new Entry{Cat=1,State=3,Pics={new Pic{Name="a",Star=true},new Pic{Name="b",Star=true}}};
   legacy.ImportLegacy();
   if(legacy.State!=2||legacy.Typical!=""||legacy.Cat!=1||!legacy.History.Any(t=>t.Contains("a、b")))throw new Exception("legacy multiple");
   legacy.Pics[1].Star=true;legacy.ImportLegacy();if(legacy.Typical!="b")throw new Exception("legacy single");
   Log("export, reopen, legacy OK");
   if(Store.Cats[3]!="其他或难以判断")throw new Exception("legacy reason changed");
   foreach(int k in new[]{2,4,5,6}){
    SelectEntry(all[k]);await images;Shot("before");
    hits.Single(h=>h.tip==Store.Cats[k]).fn();
    Star(0);Shot("selected");Finish(3);await images;
    await LoadPath(path);
    if(all[k].State!=3||all[k].Cat!=k||all[k].Typical!=all[k].Pics[0].Name)throw new Exception("reason restore");
    s.Category=k;Filter();if(rows.Count!=1||rows[0]!=all[k])throw new Exception("reason filter");
    s.Category=-1;Filter();
   }
   var export=Store.Export(Store.Base,rows,Scope());
   foreach(var name in new[]{"条码遮挡/折叠","面单反光","条码断帧","面单污损"}){
    if(File.ReadLines(Path.Combine(export,"事件明细.csv")).Count(t=>t.Contains(name))!=1||
       !File.ReadLines(Path.Combine(export,"分类汇总.csv")).Any(t=>t.StartsWith("\""+name+"\",\"1\"")))throw new Exception("category CSV");
   }
   Log("new categories, filter and export OK");
   SelectEntry(all[1]);await images;ToggleFeatured();
   if(cur.State!=3||!Store.Scan(path)[1].Featured)throw new Exception("featured persisted");
   Shot("featured");
   var pdf=Path.Combine(Store.Base,"test.pdf");
   try{Report.Export(path,all,pdf,null,default);throw new Exception("incomplete export");}
   catch(InvalidOperationException){Log("incomplete blocked");}
   var testEntries=Store.Scan(path);
   for(int j=0;j<testEntries.Count;j++){
    var item=testEntries[j];item.Cat=new[]{6,4,1}[j%3];item.State=3;item.Typical=item.Pics[0].Name;
    item.Featured=j==0||j==6;
    item.Note="仅用于导出测试，分类为模拟数据。";item.Tags.Add("局部遮挡");
    if(j==0)item.Note+=string.Concat(Enumerable.Repeat("长备注换行测试 ABC123。",65));
    Store.Save(item);
   }
   var opt=new ReportOptions();
   opt.Analysis[6]="测试分析内容。";opt.Advice[6]="测试建议内容。";
   Store.Write(Store.ReportConfig(path),opt);opt=Store.ReadOptions(path);
   using(var form=new ReportDialog(testEntries,opt)){
    form.ShowInTaskbar=false;form.Opacity=0;form.Show();
    void CaptureDialog(string name){
     using(var shot=new Bitmap(form.Width,form.Height)){
      form.DrawToBitmap(shot,new Rectangle(Point.Empty,form.Size));
      shot.Save(Path.Combine(Store.Base,name+".png"));
     }
    }
    Control Field(string name)=>form.Controls.Find(name,true).Single();
    void ClickOption(string name)=>((Button)Field(name)).PerformClick();
    CaptureDialog("options");
    form.ClientSize=new Size(940,624);
    ClickOption("edit");CaptureDialog("editor");
    ClickOption("reason6");
    if(Field("analysis").Text!="测试分析内容。")throw new Exception("reason switching");
    ClickOption("basic");ClickOption("mode1");CaptureDialog("detailed");
    if(!opt.Detailed||Field("count1").Visible||Field("edit").Visible)throw new Exception("detail layout");
    ClickOption("mode0");ClickOption("count4");
    if(opt.Limit!=0||Field("sample0").Visible)throw new Exception("all photos");
    ClickOption("count1");ClickOption("sample1");ClickOption("sort1");
    if(!opt.AutoOnly||!opt.DefaultOrder)throw new Exception("report switches");
    ClickOption("sample0");ClickOption("sort0");form.Size=form.MinimumSize;
    CaptureDialog("compact");form.Close();
   }
   var pool=testEntries.Where(t=>t.Cat==6).ToList();
   if(opt.TotalPhotos(testEntries)!=12||opt.Pick(pool).Distinct().Count()!=4||opt.Pick(pool).Count(t=>t.Featured)!=2||opt.Order(testEntries).First()!=6)throw new Exception("picks");
   await Task.Run(()=>Report.Export(path,testEntries,pdf,null,default,opt));Log("PDF OK "+new FileInfo(pdf).Length);
   foreach(int limit in new[]{2,6,9,0}){
    opt.Limit=limit;opt.AutoOnly=true;opt.DefaultOrder=true;opt.HideZero=false;
    if(opt.Pick(pool).Distinct().Count()!=(limit==0?pool.Count:limit))throw new Exception("spread");
    await Task.Run(()=>Report.Export(path,testEntries,Path.Combine(Store.Base,"limit"+limit+".pdf"),null,default,opt));
   }
   opt.Detailed=true;opt.HideZero=true;
   await Task.Run(()=>Report.Export(path,testEntries,Path.Combine(Store.Base,"detail.pdf"),null,default,opt));
   Log("all limits, detailed, settings and featured OK");
   try{Report.Export(path,testEntries,pdf,null,new System.Threading.CancellationToken(true));throw new Exception("cancel");}
   catch(OperationCanceledException){Log("cancel OK");}
   ClientSize=new Size(1260,681);SelectEntry(all.First(d=>d.Pics.Count==8));await images;Shot("small");
   stats=true;Shot("stats");stats=false;
   for(int j=0;j<all.Count;j++){SelectEntry(all[j]);await images;if(thumbs.Count!=cur.Pics.Count)throw new Exception("count "+j);if(j%10==0){Open(0);await big;Shot("stress");Log("working MB "+Process.GetCurrentProcess().WorkingSet64/1048576);}}
   for(int j=0;j<20;j++){SelectEntry(all[j]);Open(0);}
   await big;await images;if(cur!=all[19]||original==null||thumbs.Keys.Any(p=>!cur.Pics.Contains(p)))throw new Exception("stale image");
   Log("rapid change OK");
   var temp=Path.Combine(Store.Base,"fixtures");
   var d1=Path.Combine(temp,"20260101123020123");Directory.CreateDirectory(d1);Directory.CreateDirectory(Path.Combine(temp,"empty"));
   File.WriteAllText(Path.Combine(d1,"test_1.jpg"),"bad");
   await LoadPath(temp);await images;
   if(current.Error==""||cur.State!=2||all[1].State!=2)throw new Exception("bad image or empty folder");
   Log("bad and empty OK");
   var src=Directory.GetFiles(Directory.GetDirectories(path)[0],"*.jpg")[0];
   File.Copy(src,Path.Combine(d1,"test_2.jpg"));
   File.Copy(src,Path.Combine(d1,"test_1.jpg"),true);
   await LoadPath(temp);await images;
   if(cur.Pics.Count!=2||cur.State!=2||current.Error!="")throw new Exception("repair");
   cur.Cat=2;Star(1);Finish(3);
   if(cur.State!=3||cur.Typical!="test_2.jpg")throw new Exception("occluded or folded barcode");
   File.Copy(src,Path.Combine(d1,"test_3.jpg"));await LoadPath(temp);await images;
   if(cur.State!=2||cur.Pics.Count!=3||cur.Pics[2].Seen||cur.History.Count!=1)throw new Exception("changed event");
   Log("repair and review OK");
   File.Delete(Path.Combine(d1,"test_2.jpg"));await LoadPath(temp);await images;
   if(cur.Typical!=""||cur.Cat!=2||cur.State!=2)throw new Exception("deleted typical");
   Log("deleted typical OK");
   Log("OK ms "+sw.ElapsedMilliseconds+" peak MB "+Process.GetCurrentProcess().PeakWorkingSet64/1048576);
  }catch(Exception ex){Log(ex.ToString());Environment.ExitCode=1;}finally{Close();}
 }
}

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
   Finish(3);await big;Log("blocked "+cur.State+" "+original.Size+" "+original.PixelFormat);
   for(int i=1;i<cur.Pics.Count;i++){Open(i);await big;if(original==null)throw new Exception("decode");}
   Edit();cur.Cat=0;Star(8);note.Text="界面测试";Shot("photo");Finish(3);await images;
   await LoadPath(path);Log("restored "+all[1].State+" "+all[1].Note+" "+all[1].Evidence());Log(Store.Export(Store.Base,rows,Scope()));
   ClientSize=new Size(1260,681);SelectEntry(all.First(d=>d.Pics.Count==8));await images;Shot("small");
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
   await OpenPhoto(0);await OpenPhoto(1);cur.Cat=2;Finish(3);
   File.Copy(src,Path.Combine(d1,"test_3.jpg"));await LoadPath(temp);await images;
   if(cur.State!=2||cur.Pics.Count!=3||cur.Pics[2].Seen||cur.History.Count!=1)throw new Exception("changed event");
   Log("repair and review OK");
   Log("OK ms "+sw.ElapsedMilliseconds+" peak MB "+Process.GetCurrentProcess().PeakWorkingSet64/1048576);
  }catch(Exception ex){Log(ex.ToString());Environment.ExitCode=1;}finally{Close();}
 }
}

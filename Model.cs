using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;
using System.Security.Cryptography;

class Pic {
 public string Name, Stamp;
 public bool Seen, Star; // Star 仅用于导入 1.0 的多选记录
 public string Note="", Error="";
 public int W,H;
 public static Bitmap Decode(string path,int width){
  using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   var src=new BitmapImage();
   src.BeginInit(); src.StreamSource=file; src.CacheOption=BitmapCacheOption.None;
   src.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
   if(width>0)src.DecodePixelWidth=width;
   src.EndInit();
   int w=src.PixelWidth,h=src.PixelHeight;
   if((long)w*h>90000000)throw new IOException("超出单图像素限制");
   bool gray=src.Format==System.Windows.Media.PixelFormats.Gray8;
   BitmapSource pixels=src;
   if(!gray && src.Format!=System.Windows.Media.PixelFormats.Bgr24)
    pixels=new FormatConvertedBitmap(src,System.Windows.Media.PixelFormats.Bgr24,null,0);
   var bmp=new Bitmap(w,h,gray?PixelFormat.Format8bppIndexed:PixelFormat.Format24bppRgb);
   try{
    if(gray){var pal=bmp.Palette;for(int i=0;i<256;i++)pal.Entries[i]=Color.FromArgb(i,i,i);bmp.Palette=pal;}
    var bits=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,bmp.PixelFormat);
    try{pixels.CopyPixels(System.Windows.Int32Rect.Empty,bits.Scan0,bits.Stride*h,bits.Stride);}finally{bmp.UnlockBits(bits);}
    return bmp;
   }catch{bmp.Dispose();throw;}
  }
 }
}
class Entry {
 public string Dir,Id,Note="",Updated="",Extra="";
 public List<Pic> Pics=new List<Pic>();
 public List<string> Tags=new List<string>(),History=new List<string>();
 public int State,Cat=-1;
 public string When(){DateTime t;return DateTime.TryParseExact(Id,"yyyyMMddHHmmssfff",CultureInfo.InvariantCulture,DateTimeStyles.None,out t)?t.ToString("yyyy-MM-dd HH:mm:ss.fff"):"时间未知";}
 public string Reason()=>Cat<0?"":Store.Cats[Cat];
 public string Typical="";
 public bool Featured;
 public void ImportLegacy(){
  var marked=Pics.Where(p=>p.Star).ToList();
  if(marked.Count==1)Typical=marked[0].Name;
  if(marked.Count>1){
   History.Add("旧版多选照片："+string.Join("、",marked.Select(p=>p.Name)));
   Review();
  }
  foreach(var p in marked)p.Star=false;
  if(State==3&&Typical=="")Review();
 }
 public void Edit(){if(State==3){History.Add(Updated+" "+Reason()+" "+Note+" "+Typical);State=1;} if(State==0)State=1;}
 public void Review(){Edit();State=2;}
 public string Issues()=>string.Join(" ",new[]{Extra,Pics.Count==0?"无照片":"",Pics.Any(p=>p.Error!="")?"读图失败":""}.Where(x=>x!=""));
}
class Session {
 public string Path="",Current="",Photo="",Query="";
 public int State=-1,Category=-1;
 public bool Reverse,Errors;
 public Dictionary<string,string> Labels=new Dictionary<string,string>();
}
static class Store{
 public static string Base=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ScanInsight");
 // 分类下标写入本地记录，新分类只追加，界面排序单独维护。
 public static readonly string[] States={"未开始","进行中","待复核","已完成"},Cats={"码清晰完整","码褶皱或不全","条码遮挡/折叠","其他或难以判断","面单反光","条码断帧","面单污损"},Tags={"面单褶皱","局部遮挡","画面截断","模糊","反光","过暗","多件同框","未见包裹","码用途不明","其他"};
 public static readonly int[] ReasonOrder={0,1,2,4,5,6,3};
 static JavaScriptSerializer Json()=>new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
 static string Key(string dir){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(dir.ToUpperInvariant()))).Replace("-","");}
 static string FileOf(Entry e)=>Path.Combine(Base,Key(e.Dir)+".json");
 public static string ReportConfig(string root)=>Path.Combine(Base,"report-"+Key(root)+".json");
 public static ReportOptions ReadOptions(string root){
  var path=ReportConfig(root);
  return File.Exists(path)?Json().Deserialize<ReportOptions>(File.ReadAllText(path)):new ReportOptions();
 }
 public static void Write(string path,object value){
  Directory.CreateDirectory(Base);
  string tmp=path+".tmp";
  File.WriteAllText(tmp,Json().Serialize(value),new UTF8Encoding(false));
  if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
 }
 public static void Save(Entry e){e.Updated=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");Write(FileOf(e),e);}
 public static string Config=>Path.Combine(Base,"session.json");
 public static Session Restore()=>File.Exists(Config)?Json().Deserialize<Session>(File.ReadAllText(Config)):new Session();
 static bool ImageFile(string s)=>Regex.IsMatch(s,@"\.jpe?g$",RegexOptions.IgnoreCase);
 public static string No(string s){var m=Regex.Match(s,@"_(\d+)\.");return m.Success?m.Groups[1].Value:"";}
 static int Ord(string s){int n;return int.TryParse(No(s),out n)?n:int.MaxValue;}
 public static List<Entry> Scan(string path){
  var root=new DirectoryInfo(path);
  var dirs=root.GetDirectories().Where(d=>(d.Attributes&FileAttributes.ReparsePoint)==0).ToArray();
  if(root.EnumerateFiles().Any(f=>ImageFile(f.Name))&&(dirs.Length==0||Regex.IsMatch(root.Name,@"^\d{17}$")))dirs=new[]{root};
  if(dirs.Length==0)throw new IOException("请打开包含事件子目录或 JPG 照片的文件夹。");
  var list=new List<Entry>();
  foreach(var dir in dirs){
   var e=new Entry{Dir=dir.FullName,Id=dir.Name};
   string saved=FileOf(e);
   bool prior=File.Exists(saved);
   if(prior){e=Json().Deserialize<Entry>(File.ReadAllText(saved));e.ImportLegacy();}
   e.Dir=dir.FullName;e.Id=dir.Name;
   var old=e.Pics.ToDictionary(p=>p.Name,StringComparer.OrdinalIgnoreCase);
   var pics=new List<Pic>();var skipped=new List<string>();bool changed=false;
   foreach(var f in dir.GetFileSystemInfos()){
    if(!(f is FileInfo fi)||!ImageFile(f.Name)){skipped.Add(f.Name);continue;}
    string stamp=fi.Length+"-"+fi.LastWriteTimeUtc.Ticks;
    if(!old.TryGetValue(f.Name,out Pic p)||stamp!=p.Stamp){p=new Pic{Name=f.Name,Stamp=stamp};changed=true;}
    pics.Add(p);
   }
   if(prior&&(changed||old.Count!=pics.Count))e.Review();
   if(!pics.Any(p=>p.Name==e.Typical&&old.TryGetValue(p.Name,out Pic prev)&&prev==p))e.Typical="";
   if(e.Typical=="")e.Featured=false;
   e.Extra=skipped.Count>0?"已跳过 "+string.Join("、",skipped):"";
   e.Pics=pics.OrderBy(p=>Ord(p.Name)).ThenBy(p=>p.Name).ToList();
   if(pics.Count==0)e.Review();
   list.Add(e);
  }
  return list.OrderBy(e=>e.When()=="时间未知").ThenBy(e=>e.Id,StringComparer.Ordinal).ToList();
 }
 static string Field(string v){
  v=v??"";if(Regex.IsMatch(v,@"^\s*[=+\-@]"))v="'"+v;
  if(Regex.IsMatch(v,@"^\d{17}$"))v="\t"+v;
  return "\""+v.Replace("\"","\"\"")+"\"";
 }
 static void Row(StreamWriter w,params object[] fields)=>w.WriteLine(string.Join(",",fields.Select(o=>Field(Convert.ToString(o)))));
 public static string Export(string folder,List<Entry> list,string scope){
  var dest=Path.Combine(folder,"ScanInsight_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
  if(Directory.Exists(dest))throw new IOException("目标已存在");
  Directory.CreateDirectory(dest);
  using(var a=new StreamWriter(Path.Combine(dest,"事件明细.csv"),false,new UTF8Encoding(true)))
  using(var b=new StreamWriter(Path.Combine(dest,"照片明细.csv"),false,new UTF8Encoding(true)))
  using(var c=new StreamWriter(Path.Combine(dest,"分类汇总.csv"),false,new UTF8Encoding(true))){
   Row(a,"线路","事件编号","时间","相对路径","照片数","已打开原图数","状态","包裹无读原因","标签","备注","典型照片","修改时间","异常");
   Row(b,"事件编号","照片","文件序号","已打开原图","是否典型照片","备注","异常");
   foreach(var e in list){
    Row(a,Directory.GetParent(e.Dir)?.Name,e.Id,e.When(),e.Id,e.Pics.Count,e.Pics.Count(p=>p.Seen),States[e.State],e.Reason(),string.Join("、",e.Tags),e.Note,e.Typical,e.Updated,e.Issues());
    foreach(var p in e.Pics)Row(b,e.Id,p.Name,No(p.Name),p.Seen?"是":"否",p.Name==e.Typical?"是":"否",p.Note,p.Error);
   }
   int done=list.Count(e=>e.State==3);
   Row(c,"筛选范围",scope);Row(c,"事件总数",list.Count);Row(c,"照片总数",list.Sum(e=>e.Pics.Count));Row(c,"完成率",list.Count==0?"暂无数据":((double)done/list.Count).ToString("P2"));
   for(int i=0;i<4;i++)Row(c,States[i],list.Count(e=>e.State==i));
   Row(c,"主分类","事件数","占已完成比例");
   foreach(int i in ReasonOrder){int count=list.Count(e=>e.State==3&&e.Cat==i);Row(c,Cats[i],count,done==0?"暂无数据":((double)count/done).ToString("P2"));}
   Row(c,"现象标签","已完成事件数（可重复）");
   foreach(var t in Tags)Row(c,t,list.Count(e=>e.State==3&&e.Tags.Contains(t)));
  }
  return dest;
 }
}

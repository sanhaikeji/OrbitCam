using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed class Usage {
    public DateTime Last,Sample,Start;
    public string Phase;
    public double Speed=-1;
    public long Total=-1,Output=-1;
    public int[] Left={-1,-1};
    public long[] Reset=new long[2];
    public List<Tuple<DateTime,long,double>> Points=new List<Tuple<DateTime,long,double>>();
    public bool Active(DateTime now){
        return Phase!=null && (now-Last).TotalSeconds<(Phase=="已完成"||Phase=="已停止"?5:600);
    }
    public long Minute(DateTime now){
        if(Sample==default(DateTime))return -1;
        return Points.Where(v=>v.Item1>now.AddMinutes(-1)).Sum(v=>v.Item2);
    }
    static object Get(Map m,string key){
        object v;return m!=null && m.TryGetValue(key,out v)?v:null;
    }
    static long N(Map m,string key){
        long n;return long.TryParse(Convert.ToString(Get(m,key)),out n)?n:-1;
    }
    void Limit(Map m){
        long minutes=N(m,"window_minutes");
        int i=minutes==300?0:minutes==10080?1:-1;
        var used=Get(m,"used_percent");
        if(i<0 || used==null)return;
        double n;
        if(!double.TryParse(Convert.ToString(used),out n)||n<0||n>100)return;
        Left[i]=(int)Math.Round(100-n);
        Reset[i]=N(m,"resets_at");
    }
    public void Read(string line){
        if(!line.Contains("\"event_msg\"") || (line.Length>65536 && !line.Contains("\"task_complete\"")))return;
        var record=new JavaScriptSerializer().DeserializeObject(line) as Map;
        if(Get(record,"type") as string!="event_msg")return;
        DateTime t;
        if(!DateTime.TryParse(Get(record,"timestamp") as string,CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal,out t) || t<Last || t>DateTime.UtcNow.AddMinutes(1))return;
        var payload=Get(record,"payload") as Map;
        string type=Get(payload,"type") as string;
        switch(type){
            case "task_started": Start=t;Phase="处理中";Speed=-1;break;
            case "task_complete": Phase="已完成";break;
            case "turn_aborted": Phase="已停止";break;
            case "exec_command_begin": case "mcp_tool_call_begin":Phase="执行中";break;
            case "request_user_input":case "exec_approval_request": Phase="待确认";break;
            case "agent_reasoning":Phase="思考中";break;
            case "agent_message":Phase="生成中";break;
            case "item_completed":
                string kind=Get(Get(payload,"item") as Map,"type") as string;
                if(Phase==null || Phase=="已完成" || Phase=="已停止")return;
                Phase=kind=="Reasoning"?"思考中":kind=="AgentMessage"?"生成中":"处理中";break;
            case "token_count":
                var limits=Get(payload,"rate_limits") as Map;
                if(Get(limits,"limit_id")==null || Get(limits,"limit_id") as string=="codex"){
                    Limit(Get(limits,"primary") as Map);Limit(Get(limits,"secondary") as Map);
                }
                var info=Get(payload,"info") as Map;
                var totals=Get(info,"total_token_usage") as Map;
                var recent=Get(info,"last_token_usage") as Map;
                long total=N(totals,"total_tokens"),output=N(totals,"output_tokens");
                if(total<0||output<0||total==Total)return;
                bool delta=Total>=0 && total>Total && output>=Output;
                long tokens=delta?total-Total:N(recent,"total_tokens");
                long generated=delta?output-Output:N(recent,"output_tokens");
                var since=Sample>Start?Sample:Start;
                double seconds=(t-since).TotalSeconds;
                Speed=since!=default(DateTime)&&seconds>=.5&&generated>=0?generated/seconds:-1;
                Total=total;Output=output;Sample=t;
                if(tokens>=0)Points.Add(Tuple.Create(t,tokens,Speed));
                Points.RemoveAll(v=>v.Item1<t.AddSeconds(-65));
                if(Phase=="已完成"||Phase=="已停止")return;
                if(Phase==null)Phase="处理中";
                break;
            default:return;
        }
        Last=t;
    }
    public Usage Copy(){
        var u=(Usage)MemberwiseClone();
        u.Left=(int[])Left.Clone();u.Reset=(long[])Reset.Clone();
        u.Points=new List<Tuple<DateTime,long,double>>(Points);return u;
    }
}

// Follow only complete records. A resumed thread can append to an older day's file.
sealed class SessionFeed : IDisposable {
    readonly string root=Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"),"sessions");
    FileSystemWatcher watch;
    readonly object gate=new object();
    readonly HashSet<string> pending=new HashSet<string>();
    readonly Dictionary<string,Cursor> cursors=new Dictionary<string,Cursor>();
    class Cursor {public long Offset;public Usage Data=new Usage();}
    public volatile Usage Current=new Usage();
    volatile bool closed;
    public void Start(){new System.Threading.Thread(Loop){IsBackground=true}.Start();}
    void Changed(object sender,FileSystemEventArgs e){lock(gate)pending.Add(e.FullPath);}
    void Loop(){
        while(!closed){
            try{
                if(watch==null && Directory.Exists(root)){
                    watch=new FileSystemWatcher(root,"rollout-*.jsonl"){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size};
                    watch.Changed+=Changed;watch.Created+=Changed;watch.EnableRaisingEvents=true;
                    for(int day=0;day<2;day++){
                        string folder=Path.Combine(root,DateTime.Now.AddDays(-day).ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
                        if(Directory.Exists(folder))foreach(var f in new DirectoryInfo(folder).GetFiles("rollout-*.jsonl").OrderByDescending(v=>v.LastWriteTimeUtc).Take(5))
                            if(f.LastWriteTimeUtc>DateTime.UtcNow.AddMinutes(-12))lock(gate)pending.Add(f.FullName);
                    }
                }
                string[] files;
                lock(gate){files=pending.ToArray();pending.Clear();}
                foreach(string file in files){
                    try{Tail(file);}catch(IOException){if(File.Exists(file))lock(gate)pending.Add(file);}
                    catch(UnauthorizedAccessException){}
                }
                if(cursors.Count>0){
                    var now=DateTime.UtcNow;
                    var best=cursors.Values.Select(v=>v.Data).OrderByDescending(v=>v.Active(now)&&v.Phase!="已完成"&&v.Phase!="已停止").ThenByDescending(v=>v.Last).First();
                    Current=best.Copy();
                    foreach(var key in cursors.Where(k=>k.Value.Data.Last<now.AddHours(-1)).Select(k=>k.Key).ToList())cursors.Remove(key);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ObjectDisposedException){return;}
            System.Threading.Thread.Sleep(650);
        }
        if(watch!=null)watch.Dispose();
    }
    void Tail(string file){
        Cursor c;
        if(!cursors.TryGetValue(file,out c))cursors[file]=c=new Cursor();
        using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(f.Length<c.Offset){cursors[file]=c=new Cursor();}
            long end=f.Length;
            if(end-c.Offset>2097152)c.Offset=end-2097152;
            if(end<=c.Offset)return;
            f.Position=c.Offset;
            byte[] buf=new byte[end-c.Offset];
            int n=f.Read(buf,0,buf.Length),start=0;
            for(int i=0;i<n;i++)if(buf[i]==10){
                try{c.Data.Read(Encoding.UTF8.GetString(buf,start,i-start));}
                catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
                start=i+1;
            }
            c.Offset+=start;
            if(start<n || f.Position<f.Length)lock(gate)pending.Add(file);
        }
    }
    public void Dispose(){closed=true;}
}

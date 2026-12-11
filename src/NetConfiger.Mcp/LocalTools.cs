using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;

namespace NetConfiger.Mcp;

[McpServerToolType]
internal sealed class LocalTools(LocalApproval approval,Sessions sessions)
{
    private static readonly UTF8Encoding Utf8=new(false,true);
    private static readonly SemaphoreSlim Mutation=new(1,1);
    internal static string FullPath(string path)
    {
        if(!Path.IsPathFullyQualified(path))throw new ArgumentException("An absolute local path is required.");
        if(path.StartsWith(@"\\.\",StringComparison.Ordinal)||path.StartsWith(@"\\?\",StringComparison.Ordinal))throw new ArgumentException("Device paths are unsupported.");
        return Path.GetFullPath(path);
    }
    private Task<T> Run<T>(string name,object args,Func<T> f,CancellationToken ct)=>approval.Run(name,args,()=>Task.Run(f,ct),ct);
    private Task<T> Change<T>(string name,object args,Func<T> f,CancellationToken ct)=>approval.Run(name,args,async()=>{
        await Mutation.WaitAsync(ct);try{return await Task.Run(f,ct);}finally{Mutation.Release();}
    },ct);
    private static string ReadSmall(string path)
    {
        var info=new FileInfo(FullPath(path));
        if(info.Length>8*1024*1024)throw new IOException("File exceeds 8 MiB edit limit.");
        return File.ReadAllText(info.FullName,Utf8);
    }
    private static void AtomicWrite(string p,string text)
    {
        if(Encoding.UTF8.GetByteCount(text)>8*1024*1024)throw new ArgumentException("Content exceeds 8 MiB.");
        var dir=Path.GetDirectoryName(p)??throw new ArgumentException("File path expected.");
        var temp=Path.Combine(dir,".netconfiger-"+Guid.NewGuid().ToString("N")+".tmp");
        try{File.WriteAllText(temp,text,Utf8);if(File.Exists(p))File.Replace(temp,p,null);else File.Move(temp,p);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }

    [McpServerTool(Name="read_file"),Description("Read a UTF-8 text file using zero-based line offsets. Bounded response; continue with nextOffset.")]
    public Task<object> ReadFile(string path,int offset=0,int length=200,CancellationToken ct=default)=>Run<object>("read_file",new{path,offset,length},()=>{
        int start=Math.Max(0,offset),max=Math.Clamp(length,1,1000);
        var lines=new List<string>();int i=0,chars=0;bool more=false;
        using var reader=new StreamReader(FullPath(path),Utf8,true);
        string? line;while((line=reader.ReadLine())!=null){ct.ThrowIfCancellationRequested();if(i++<start)continue;
            if(lines.Count>=max||chars+line.Length>65536){more=true;break;}lines.Add(line);chars+=line.Length+1;}
        if(more&&lines.Count==0)throw new IOException("A line exceeds output budget; use byte-range read.");
        return new{path,lines,nextOffset=start+lines.Count,hasMore=more};
    },ct);

    [McpServerTool(Name="read_bytes"),Description("Read a bounded binary byte range as base64, with nextOffset.")]
    public Task<object> ReadBytes(string path,long offset=0,int length=16384,CancellationToken ct=default)=>Run<object>("read_bytes",new{path,offset,length},()=>{
        using var f=File.OpenRead(FullPath(path));f.Position=Math.Clamp(offset,0,f.Length);
        var b=new byte[Math.Clamp(length,1,49152)];int n=f.ReadAtLeast(b,b.Length,false);
        return new{base64=Convert.ToBase64String(b,0,n),nextOffset=f.Position,hasMore=f.Position<f.Length,totalBytes=f.Length};
    },ct);

    [McpServerTool(Name="write_file"),Description("Write UTF-8 text atomically. Existing files require overwrite=true. Parent directory must exist.")]
    public Task<object> WriteFile(string path,string content,bool overwrite=false,CancellationToken ct=default)=>Change<object>("write_file",new{path,content,overwrite},()=>{
        string p=FullPath(path);if(File.Exists(p)&&!overwrite)throw new IOException("File already exists; explicitly authorize overwrite.");
        AtomicWrite(p,content);return new{path=p,bytes=Encoding.UTF8.GetByteCount(content)};
    },ct);

    [McpServerTool(Name="edit_block"),Description("Replace exactly one matching text block. Reject absent or ambiguous matches.")]
    public Task<object> EditBlock(string path,string oldText,string newText,CancellationToken ct=default)=>Change<object>("edit_block",new{path,oldText,newText},()=>{
        if(oldText.Length==0)throw new ArgumentException("Old text cannot be empty.");
        string p=FullPath(path),s=ReadSmall(p);int i=s.IndexOf(oldText,StringComparison.Ordinal);
        if(i<0||s.IndexOf(oldText,i+oldText.Length,StringComparison.Ordinal)>=0)throw new IOException("Expected exactly one matching block.");
        AtomicWrite(p,s[..i]+newText+s[(i+oldText.Length)..]);return new{path=p,replacements=1};
    },ct);

    [McpServerTool(Name="list_directory"),Description("List a bounded page of direct directory entries. Does not traverse reparse points.")]
    public Task<object> ListDirectory(string path,int offset=0,int limit=200,CancellationToken ct=default)=>Run<object>("list_directory",new{path,offset,limit},()=>{
        var dir=new DirectoryInfo(FullPath(path));int start=Math.Max(0,offset),max=Math.Clamp(limit,1,500);
        var all=dir.EnumerateFileSystemInfos().Skip(start).Take(max+1).ToArray();
        var entries=all.Take(max).Select(x=>new{x.Name,directory=x is DirectoryInfo,reparsePoint=(x.Attributes&FileAttributes.ReparsePoint)!=0,length=x is FileInfo f?(long?)f.Length:null,modified=x.LastWriteTimeUtc}).ToArray();
        return new{entries,nextOffset=start+entries.Length,hasMore=all.Length>max};
    },ct);

    [McpServerTool(Name="get_file_info"),Description("Return local file or directory metadata.")]
    public Task<object> FileInfoTool(string path,CancellationToken ct=default)=>Run<object>("get_file_info",new{path},()=>{
        string p=FullPath(path);var attr=File.GetAttributes(p);
        return new{path=p,directory=attr.HasFlag(FileAttributes.Directory),attributes=attr.ToString(),length=File.Exists(p)?(long?)new FileInfo(p).Length:null,modified=File.GetLastWriteTimeUtc(p)};
    },ct);

    [McpServerTool(Name="create_directory"),Description("Create a local directory and missing parents.")]
    public Task<object> CreateDirectory(string path,CancellationToken ct=default)=>Change<object>("create_directory",new{path},()=>new{path=Directory.CreateDirectory(FullPath(path)).FullName},ct);

    [McpServerTool(Name="move_file"),Description("Move or rename a file or directory. Destination must not exist.")]
    public Task<object> MoveFile(string source,string destination,CancellationToken ct=default)=>Change<object>("move_file",new{source,destination},()=>{
        var from=FullPath(source);var to=FullPath(destination);if(Directory.Exists(from))Directory.Move(from,to);else File.Move(from,to,false);return new{source=from,destination=to};
    },ct);

    [McpServerTool(Name="search_files"),Description("Search filenames or UTF-8 file contents under a directory. Bounded traversal and regex timeout; skips reparse points.")]
    public Task<object> SearchFiles(string path,string query,bool content=false,bool regex=false,int limit=100,CancellationToken ct=default)=>Run<object>("search_files",new{path,query,content,regex,limit},()=>{
        if(string.IsNullOrEmpty(query)||query.Length>2048)throw new ArgumentException("Query length must be 1..2048.");
        var pattern=regex?new Regex(query,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100)):null;
        bool Match(string s)=>pattern?.IsMatch(s)??s.Contains(query,StringComparison.OrdinalIgnoreCase);
        var opts=new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint,MaxRecursionDepth=32};
        var matches=new List<object>();int scanned=0;bool truncated=false;var sw=System.Diagnostics.Stopwatch.StartNew();
        foreach(var f in Directory.EnumerateFiles(FullPath(path),"*",opts)){
            ct.ThrowIfCancellationRequested();if(++scanned>10000||sw.Elapsed>TimeSpan.FromSeconds(15)){truncated=true;break;}
            if(content){try{if(new FileInfo(f).Length>1024*1024)continue;int line=0;
                foreach(var text in File.ReadLines(f,Utf8)){ct.ThrowIfCancellationRequested();line++;if(Match(text))matches.Add(new{path=f,line,text=text[..Math.Min(300,text.Length)]});if(matches.Count>=Math.Clamp(limit,1,500)||sw.Elapsed>TimeSpan.FromSeconds(15))break;}
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(DecoderFallbackException){}}
            else if(Match(Path.GetFileName(f)))matches.Add(new{path=f});
            if(matches.Count>=Math.Clamp(limit,1,500)||sw.Elapsed>TimeSpan.FromSeconds(15)){truncated=true;break;}
        }
        return new{matches,scanned,truncated};
    },ct);

    [McpServerTool(Name="start_process"),Description("Start a locally authorized PowerShell or CMD command. Returns a managed PID; poll output separately.")]
    public Task<object> StartProcess(string command,string? cwd=null,string shell="powershell",CancellationToken ct=default)=>Run<object>("start_process",new{command,cwd,shell},()=>new{pid=sessions.Start(command,cwd,shell)},ct);

    [McpServerTool(Name="read_process_output"),Description("Read incremental output from a managed terminal session; use returned nextOffset.")]
    public Task<object> ReadProcess(int pid,long offset=0,int length=16384,CancellationToken ct=default)=>Run<object>("read_process_output",new{pid,offset,length},()=>sessions.Read(pid,offset,length),ct);

    [McpServerTool(Name="interact_with_process"),Description("Send a line of input to a managed terminal session.")]
    public Task<object> Interact(int pid,string input,CancellationToken ct=default)=>approval.Run<object>("interact_with_process",new{pid,input},async()=>{await sessions.Input(pid,input,ct);return new{pid,sent=true};},ct);

    [McpServerTool(Name="list_sessions"),Description("List terminal sessions owned by this MCP engine.")]
    public Task<object> ListSessions(CancellationToken ct=default)=>Run<object>("list_sessions",new{},sessions.List,ct);

    [McpServerTool(Name="force_terminate"),Description("Terminate only a process tree started and managed by this MCP engine.")]
    public Task<object> Stop(int pid,CancellationToken ct=default)=>Run<object>("force_terminate",new{pid},()=>{sessions.Stop(pid);return new{pid,stopped=true};},ct);

    [McpServerTool(Name="release_session"),Description("Release the retained output and handles of an exited terminal session.")]
    public Task<object> Release(int pid,CancellationToken ct=default)=>Run<object>("release_session",new{pid},()=>{sessions.Release(pid);return new{pid,released=true};},ct);
}

using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Net.WebSockets;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Collections.Generic;
using System.Linq;

class ParryLive : Form {
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static byte[] Resource(string name){
        using(var input=typeof(ParryLive).Assembly.GetManifestResourceStream(name)){
            if(input==null)throw new IOException(Tr("Falta el recurso ")+name);
            using(var output=new MemoryStream()){
                input.CopyTo(output);
                return output.ToArray();
            }
        }
    }
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    
    static readonly string[] Names={"Verde","Morado","Blanco","Negro","Azul","Rojo","Oro","Turquesa","Rosa","Cobre"};
    static readonly string[] Swatches={"46E58F","AF76FF","FAFAFA","08090D","4089FF","FF3949","FFC64D","3CEBD8","FF67A3","FF884A"};
    static readonly Color Ink=Color.FromArgb(21,23,30),Accent=Color.FromArgb(255,106,91);
    readonly Label state=new Label();
    readonly Button[] buttons=new Button[Items.Length];
    int current=-1;
    bool busy;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    static async Task<Dictionary<string,object>> Receive(ClientWebSocket socket,CancellationToken token){
        var data=new byte[786432]; int used=0;
        while(used<data.Length){
            var part=await socket.ReceiveAsync(new ArraySegment<byte>(data,used,data.Length-used),token);
            if(part.MessageType==WebSocketMessageType.Close)throw new IOException(Tr("Conexión cerrada."));
            used+=part.Count;
            if(part.EndOfMessage)return Json.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(data,0,used));
        }
        throw new IOException(Tr("Respuesta demasiado larga."));
    }
    static readonly int[] MoreBlood={228001,230001,230503,230505,230508,231001,231503,231505,231508,300002,300012,300022,303001,303013,303091,310171,310173,310181,310183,310391,600810,611400,611403,615040,615041,650301,650302,674020,695290,1003001,650690,650691,650692,7100030,7100040,7100042,650130,650131,650132,650133,650134,650135,650136,671100,671102,671103,671105,671106,7112020,7112030,7112420,7112450,7112460,7112471,7112481,7320901,7340501,696015,651000,651001,651002,651021,651025,651026,651060,675201};
    static int bloodCount;
    static string appliedBlood;
    static string verifiedBlood;
    static string BloodKey(){return (options.Blood??"original")+"/"+options.BloodGlow;}
    static byte[] BloodEffect(int id,string color,string glow){
        var bytes=Resource("Blood"+id+".fxr");
        if(color==null)return bytes;
        return Tune(bytes,Combination.Defaults(),color,glow??color);
    }
    static async Task<object[]> ReadBatch(ClientWebSocket socket,int[] ids,CancellationToken token){
            var queryId=Guid.NewGuid().ToString("N");
            var query=Json.Serialize(new {request_id=queryId,type="get_fxrs",ids=ids});
            await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(query)),WebSocketMessageType.Text,true,token);
            var result=await Receive(socket,token);
            if((string)result["request_id"]!=queryId||!Convert.ToBoolean(result["success"]))
                throw new IOException(Tr("FXR no pudo confirmar los colores."));
            var fields=(Dictionary<string,object>)result["data"];
            var loaded=((System.Collections.IEnumerable)fields["fxrs"]).Cast<object>().ToArray();
            if(loaded.Length!=ids.Length)throw new IOException(Tr("Faltan efectos por confirmar."));

        return loaded;
    }
    static async Task Reload(int i,bool verifyOnly){var all=Payload(i);
        var key=BloodKey();var color=options.Blood;var glow=options.BloodGlow;
        if(color!=null&&zoneKey==null)await SendBatch(null,true);
        bool extra=options.ExtrasUsed&&(verifyOnly?verifiedBlood:appliedBlood)!=key;
        var batch=new List<string>();int size=0;
        foreach(var item in all){
            if(size+item.Length>500000){await SendBatch(batch.ToArray(),verifyOnly);batch.Clear();size=0;}
            batch.Add(item);size+=item.Length;
        }
        if(batch.Count>0)await SendBatch(batch.ToArray(),verifyOnly);
        if(!extra)return;
        bloodCount=0;batch.Clear();size=0;
        foreach(int id in MoreBlood){
            var item=Convert.ToBase64String(BloodEffect(id,color,glow));
            if(size+item.Length>500000){await SendBatch(batch.ToArray(),verifyOnly,true);batch.Clear();size=0;}
            batch.Add(item);size+=item.Length;
        }
        if(batch.Count>0)await SendBatch(batch.ToArray(),verifyOnly,true);
        if(verifyOnly)verifiedBlood=key;
        else{appliedBlood=key;verifiedBlood=null;}
    }
    static string zoneKey;
    static async Task SendBatch(string[] payload,bool verifyOnly,bool optional=false){
        
        using(var socket=new ClientWebSocket())
        using(var timeout=new CancellationTokenSource(6500)){
            var token=timeout.Token;
            socket.Options.Proxy=null;
            await socket.ConnectAsync(new Uri("ws://127.0.0.1:24621/"),token);
            var info=await Receive(socket,token);
            string game=Convert.ToString(info["game"]).ToLowerInvariant();
            if((string)info["type"]!="server_info" || !(game.Contains("sekiro")||game=="sdt") ||
               !Convert.ToBoolean(((Dictionary<string,object>)info["features"])["reload"]))
                throw new IOException(Tr("Se necesita el servicio de recarga de Sekiro."));
            if(payload==null){
                var zones=await ReadBatch(socket,new[]{7100031,180124,815021,651040,240000},token);
                string now=String.Concat(zones.Select(z=>String.IsNullOrEmpty(z as string)?"0":"1"));
                if(zoneKey!=null&&zoneKey!=now)appliedBlood=verifiedBlood=null;
                zoneKey=now;
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"OK",token);return;
            }
            int[] ids=payload.Select(data=>BitConverter.ToInt32(Convert.FromBase64String(data),12)).ToArray();
            if(optional&&!verifyOnly){
                var current=await ReadBatch(socket,ids,token);
                var indexes=Enumerable.Range(0,ids.Length).Where(n=>current[n] is string&&!String.IsNullOrEmpty((string)current[n])&&(string)current[n]!=payload[n]).ToArray();
                if(indexes.Length==0){await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"OK",token);return;}
                foreach(int n in indexes){
                    var bytes=Convert.FromBase64String((string)current[n]);
                    if(bytes.Length!=Convert.FromBase64String(payload[n]).Length||BitConverter.ToInt32(bytes,12)!=ids[n])throw new IOException(Tr("Versión FXR distinta ")+ids[n]);
                }
                ids=indexes.Select(n=>ids[n]).ToArray();payload=indexes.Select(n=>payload[n]).ToArray();
            }
            if(!verifyOnly){
            string id=Guid.NewGuid().ToString("N");
            var request=Json.Serialize(new {request_id=id,type="reload_fxrs",fxrs=payload});
            await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(request)),WebSocketMessageType.Text,true,token);
            var response=await Receive(socket,token);
            if((string)response["request_id"]!=id || !Convert.ToBoolean(response["success"]))
                throw new IOException(Convert.ToString(response["message"]));
            }
            var loaded=await ReadBatch(socket,ids,token);
            for(int n=0;n<ids.Length;n++){
                if(optional&&String.IsNullOrEmpty(loaded[n] as string))continue;
                if(optional)bloodCount++;
                if(loaded[n] as string==payload[n])continue;
                var expected=Convert.FromBase64String(payload[n]);
                var actual=Convert.FromBase64String(loaded[n] as string??"");
                if(actual.Length!=expected.Length||BitConverter.ToInt32(actual,12)!=ids[n])
                    throw new IOException(Tr("Efecto pendiente ")+ids[n]);
                if(ids[n]==201000)continue;
                foreach(var field in Channels[ids[n].ToString()]){
                    for(int offset=field[0];offset<field[0]+12;offset++){
                        if(actual[offset]!=expected[offset])throw new IOException(Tr("Color pendiente ")+ids[n]);
                    }
                }
            }

            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"OK",token);
        }
    }
    async void Apply(int i){
        if(busy)return;
        busy=true;
        state.Text="Conectando  ·  "+Title(i);
        try{
            await Reload(i);
            current=i;
            for(int j=0;j<buttons.Length;j++)buttons[j].FlatAppearance.BorderColor=j==i?Accent:Color.FromArgb(56,60,74);
            state.Text=String.Format("{0:00} / 21    {1}    ·    Anillo {2}    /    Chispas {3}",i+1,Title(i),Items[i][2],Items[i][3]);
            Text="Parry Live   ·   "+Title(i);
        }catch(WebSocketException){state.Text="Sin conexión. Activa FXR con la partida cargada y vuelve al juego unos segundos.";}
        catch(OperationCanceledException){state.Text="Tiempo agotado. Vuelve al juego y pulsa F8.";}
        catch(Exception ex){state.Text="Error de recarga · "+ex.Message;}
        finally{busy=false;}
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312){
            int pid; GetWindowThreadProcessId(GetForegroundWindow(),out pid);
            try{
                using(var p=Process.GetProcessById(pid)){
                    if(p.ProcessName=="sekiro"||pid==Process.GetCurrentProcess().Id)
                        Apply((current+(m.WParam.ToInt32()==1?(current<0?0:-1):1)+Items.Length)%Items.Length);
                }
            }catch(ArgumentException){}
        }
        base.WndProc(ref m);
    }
    void Place(Control c,int x,int y,int w,int h,string text,float size){
        c.SetBounds(x,y,w,h); c.Text=text; c.Font=new Font("Segoe UI",size); Controls.Add(c);
    }
    Button Make(int x,int y,int w,string name){
        var b=new Button{BackColor=Color.FromArgb(34,37,48),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderColor=Color.FromArgb(56,60,74);
        Place(b,x,y,w,42,name,10);return b;
    }
    void EnableFXR(){
        try{
            string[] games={"sekiro","eldenring","nightreign","darksoulsiii","armoredcore6","start_protected_game"};
            if(Process.GetProcessesByName("sekiro").Length!=1||games.Skip(1).Any(n=>Process.GetProcessesByName(n).Length>0))
                throw new IOException("Abre solo una partida de Sekiro y cierra otros juegos de FromSoftware.");
            string dir=Path.Combine(Root,"FXR");
            if(!File.Exists(Path.Combine(dir,"fxr_ws_reloader.dll")) || !File.Exists(Path.Combine(dir,"reloader-injector.exe")))
                throw new IOException("Extrae el ZIP completo. La carpeta FXR debe estar junto a ParryLive.exe.");
            Process.Start(new ProcessStartInfo(Path.Combine(dir,"reloader-injector.exe")){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true});
            state.Text="Vuelve a Sekiro unos segundos y pulsa F8 para aplicar el primer color.";
        }catch(Exception e){state.Text=e.Message;}
    }
    ParryLive(){
        Text="Parry Live"; BackColor=Ink; ForeColor=Color.White; ClientSize=new Size(780,608);
        FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
        Place(new Label(),24,16,320,45,"Parry Live",22);
        Make(540,20,216,"Activar FXR en Sekiro").Click+=(s,e)=>EnableFXR();
        Place(new Label(),26,68,735,28,"F7   Anterior        F8   Siguiente        ·        También puedes elegir un color con un clic.",10);
        int[] rows=new int[3];
        for(int col=0;col<3;col++)Place(new Label{ForeColor=Accent},26+col*246,109,230,26,new[]{"COLORES","DÚOS","ECLIPSE"}[col],10);
        for(int i=0;i<Items.Length;i++){
            int k=i,col=i<6?0:i<13?1:2;
            var b=buttons[i]=Make(24+col*246,140+rows[col]++*49,238,Title(i));
            b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(49,0,0,0);
            b.Click+=(s,e)=>Apply(k);
            b.Paint+=(s,e)=>{
                e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                for(int j=0;j<2;j++){
                    var color=ColorTranslator.FromHtml("#"+Swatches[Array.IndexOf(Names,Items[k][2+j])]);
                    using(var brush=new SolidBrush(color))e.Graphics.FillEllipse(brush,12+16*j,14,13,13);
                    e.Graphics.DrawEllipse(Pens.Gray,12+16*j,14,13,13);
                }
            };
        }
        Place(state,24,548,730,56,"Carga la partida, activa FXR una vez por sesión y selecciona una variante.",11);
        Shown+=(s,e)=>{
            if(!left||!right)state.Text="Algún atajo está ocupado. Usa los botones con Alt+Tab.";
        };
    }
    [STAThread] static int Main(string[] args){
        if(args.Contains("--check")){
            for(int i=0;i<Items.Length;i++)Reload(i).GetAwaiter().GetResult();
            return 0;
        }
        Application.EnableVisualStyles();
        Application.Run(new ParryLive());return 0;
    }
}







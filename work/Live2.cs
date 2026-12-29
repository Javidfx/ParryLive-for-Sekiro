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

using System.Drawing.Drawing2D;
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
                try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"OK",token); } catch(WebSocketException) {}return;
            }
            int[] ids=payload.Select(data=>BitConverter.ToInt32(Convert.FromBase64String(data),12)).ToArray();
            if(optional&&!verifyOnly){
                var current=await ReadBatch(socket,ids,token);
                var indexes=Enumerable.Range(0,ids.Length).Where(n=>current[n] is string&&!String.IsNullOrEmpty((string)current[n])&&(string)current[n]!=payload[n]).ToArray();
                if(indexes.Length==0){try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"OK",token); } catch(WebSocketException) {}return;}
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

            try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"OK",token); } catch(WebSocketException) {}
        }
    }
    static readonly string[] Components={"fxr_ws_reloader.dll","fxr_ws_reloader_config.json","reloader-injector.exe"};
    static readonly string[] Digests={
        "D55BC608A43C03C2C658F1D53ABA42415572153C410BB4624CCB54D21685308E",
        "4231FBC8ECE597016954C91AA31969E2913130CC3B7E931F052DAC5A326E15B5",
        "E790983D04612D936BA1D2B5891A827A8B71A01B6A716E8292767E65C5BC336B"};
    static string HashOf(byte[] bytes){
        using(var sha=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
    }
    static bool ReadyFXR(string dir){
        for(int k=0;k<Components.Length;k++){
            string path=Path.Combine(dir,Components[k]);
            if(!File.Exists(path)||HashOf(File.ReadAllBytes(path))!=Digests[k])return false;
        }
        return true;
    }
    static void UnpackFXR(string dir,byte[] archive){
        if(HashOf(archive)!="3EE488029C567A9852B33A37F6ACCF9366A2C80E905D87942B0A5AB9B5ADDCC8")
            throw new InvalidDataException(Tr("Descarga FXR no válida."));
        Directory.CreateDirectory(dir);
        using(var zip=new System.IO.Compression.ZipArchive(new MemoryStream(archive),System.IO.Compression.ZipArchiveMode.Read)){
            for(int k=0;k<Components.Length;k++){
                var path=Path.Combine(dir,Components[k]);
                if(File.Exists(path)&&HashOf(File.ReadAllBytes(path))==Digests[k])continue;
                string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    using(var input=zip.GetEntry(Components[k]).Open())
                    using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
                    if(HashOf(File.ReadAllBytes(tmp))!=Digests[k])throw new InvalidDataException(Tr("Descarga FXR no válida."));
                    if(File.Exists(path))File.Replace(tmp,path,path+"."+Guid.NewGuid().ToString("N")+".bak");
                    else File.Move(tmp,path);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
        }
        if(!ReadyFXR(dir))throw new IOException(Tr("Descarga FXR no válida."));
    }
    static async Task SetupFXR(string dir){
        if(ReadyFXR(dir))return;
        System.Net.ServicePointManager.SecurityProtocol|=System.Net.SecurityProtocolType.Tls12;
        using(var client=new System.Net.Http.HttpClient()){
            client.Timeout=TimeSpan.FromSeconds(45);
            client.MaxResponseContentBufferSize=1129671;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ParryLive/5.8");
            var bytes=await client.GetByteArrayAsync("https://github.com/EvenTorset/fxr-ws-reloader/releases/download/v3.3.1/fxr_ws_reloader.zip").ConfigureAwait(false);
            UnpackFXR(dir,bytes);
        }
    }

    static int language;
    static readonly string[] languages={"English","Español","Français"};
    static readonly Dictionary<string,string[]> words=new Dictionary<string,string[]>{
        {"Descarga FXR no válida.",new[]{"Invalid FXR download.","Téléchargement FXR invalide."}},
        {"Descargando FXR desde GitHub…",new[]{"Downloading FXR from GitHub…","Téléchargement de FXR depuis GitHub…"}},
        {"Comprueba tu conexión a GitHub.",new[]{"Check your connection to GitHub.","Vérifiez votre connexion à GitHub."}},
        {"Verde",new[]{"Green","Vert"}},
        {"Morado",new[]{"Purple","Violet"}},
        {"Blanco",new[]{"White","Blanc"}},
        {"Negro",new[]{"Black","Noir"}},
        {"Azul",new[]{"Blue","Bleu"}},
        {"Rojo",new[]{"Red","Rouge"}},
        {"Oro",new[]{"Gold","Or"}},
        {"Turquesa",new[]{"Turquoise","Turquoise"}},
        {"Rosa",new[]{"Pink","Rose"}},
        {"Cobre",new[]{"Copper","Cuivre"}},
        {"Aurora",new[]{"Aurora","Aurore"}},
        {"Glaciar",new[]{"Glacier","Glacier"}},
        {"Ocaso",new[]{"Sunset","Crépuscule"}},
        {"Fénix",new[]{"Phoenix","Phénix"}},
        {"Mi mezcla",new[]{"My blend","Mon mélange"}},
        {"General",new[]{"All sizes","Toutes"}},
        {"S/M · Menor",new[]{"S/M · Small","S/M · Petit"}},
        {"L · Grande",new[]{"L · Large","L · Grand"}},
        {"LL · Extra",new[]{"LL · Extra","LL · Extra"}},
        {"LLL · Máx.",new[]{"LLL · Max","LLL · Max"}},
        {"Aplica el color a todos los tamaños.",new[]{"Apply the color to every size.","Appliquer la couleur à toutes les tailles."}},
        {"Pequeño y mediano comparten las chispas.",new[]{"Small and medium share the same sparks.","Les tailles S et M partagent les mêmes étincelles."}},
        {"L   ·   Impacto visual grande.",new[]{"L   ·   Large impact.","L   ·   Grand impact."}},
        {"LL   ·   Impacto visual extragrande.",new[]{"LL   ·   Extra large impact.","LL   ·   Très grand impact."}},
        {"LLL   ·   El mayor destello de bloqueo.",new[]{"LLL   ·   Largest block flash.","LLL   ·   Éclair de garde maximal."}},
        {"Brillo",new[]{"Brightness","Luminosité"}},
        {"Contraste",new[]{"Contrast","Contraste"}},
        {"Saturación",new[]{"Saturation","Saturation"}},
        {"Resplandor",new[]{"Glow","Lueur"}},
        {"Luz del impacto",new[]{"Impact light","Lumière du choc"}},
        {"Intensidad del efecto",new[]{"Effect intensity","Intensité de l’effet"}},
        {"Diferencia entre luces y sombras",new[]{"Light and shadow balance","Écart entre ombres et lumières"}},
        {"Intensidad de los colores",new[]{"Color intensity","Intensité des couleurs"}},
        {"Halo alrededor del destello",new[]{"Glow around the flash","Halo autour de l’éclair"}},
        {"Iluminación del choque",new[]{"Light at the point of impact","Éclairage à l’impact"}},
        {"Guardar ajustes",new[]{"Save settings","Enregistrer les réglages"}},
        {"Original",new[]{"Original","D’origine"}},
        {"Personalizado",new[]{"Custom","Personnalisé"}},
        {"Otros  /  Viento",new[]{"Other  /  Wind","Autres  /  Vent"}},
        {"Otros  /  Sangre",new[]{"Other  /  Blood","Autres  /  Sang"}},
        {"Parry perfecto",new[]{"Perfect deflect","Déviation parfaite"}},
        {"Salto sobre el enemigo · Experimental",new[]{"Enemy vault · Experimental","Saut sur l’ennemi · Expérimental"}},
        {"Sangre general",new[]{"Blood effects","Effets de sang"}},
        {"Puede afectar también al Mikiri.",new[]{"May also affect Mikiri Counter.","Peut aussi modifier le contre Mikiri."}},
        {"Golpes, ejecuciones y sangre de cada zona",new[]{"Hits, deathblows and area effects","Coups, exécutions et effets de zone"}},
        {"Viento original",new[]{"Reset wind","Vent d’origine"}},
        {"Sangre original",new[]{"Reset blood","Sang d’origine"}},
        {"Ir a Sangre",new[]{"Go to Blood","Voir le sang"}},
        {"Ir a Viento",new[]{"Go to Wind","Voir le vent"}},
        {"Reemplaza los colores individuales.",new[]{"Replaces individual colors.","Remplace les couleurs individuelles."}},
        {"Usa el color general.",new[]{"Uses the shared color.","Utilise la couleur commune."}},
        {"Color propio de esta variante.",new[]{"This size has its own color.","Couleur propre à cette taille."}},
        {"Original normal",new[]{"Reset block","Garde d’origine"}},
        {"Usar general",new[]{"Use shared color","Couleur commune"}},
        {"Desvincular",new[]{"Unlink","Dissocier"}},
        {"Seguir al perfecto",new[]{"Match perfect","Lier à la déviation"}},
        {"Copiar perfecto",new[]{"Copy perfect","Copier la déviation"}},
        {"Haz clic en el paisaje para repetir el parry.",new[]{"Click the landscape to replay the deflect.","Cliquez sur le paysage pour revoir la déviation."}},
        {"Bloqueo normal personalizado",new[]{"Custom block","Garde personnalisée"}},
        {"Bloqueo normal original",new[]{"Original block","Garde d’origine"}},
        {"Perfecto",new[]{"Perfect","Parfait"}},
        {"Otros",new[]{"Other","Autres"}},
        {"Avanzado",new[]{"Advanced","Avancé"}},
        {"Ajustes avanzados",new[]{"Advanced settings","Réglages avancés"}},
        {"Bloqueo normal",new[]{"Normal block","Garde normale"}},
        {"Suelta el deslizador para aplicar. El centro equivale al 100 %.",new[]{"Release the slider to apply. The midpoint is 100%.","Relâchez le curseur pour appliquer. Le centre vaut 100 %."}},
        {"Restablecer",new[]{"Reset","Réinitialiser"}},
        {"Volver a colores",new[]{"Back to colors","Retour aux couleurs"}},
        {"Pack inválido",new[]{"Invalid pack","Pack invalide"}},
        {"Canal FXR inesperado.",new[]{"Unexpected FXR channel.","Canal FXR inattendu."}},
        {"FXR incompleto.",new[]{"Incomplete FXR.","FXR incomplet."}},
        {"Buscando Sekiro…",new[]{"Looking for Sekiro…","Recherche de Sekiro…"}},
        {"Esperando a Sekiro   ·   Vista previa disponible",new[]{"Waiting for Sekiro   ·   Preview available","En attente de Sekiro   ·   Aperçu disponible"}},
        {"Abre solo una instancia de Sekiro.",new[]{"Open only one instance of Sekiro.","Ouvrez une seule instance de Sekiro."}},
        {"Esperando a que Sekiro termine de iniciar…",new[]{"Waiting for Sekiro to start…","Démarrage de Sekiro…"}},
        {"Viento",new[]{"Wind","Vent"}},
        {"Sangre",new[]{"Blood","Sang"}},
        {"Original · Ambos parrys",new[]{"Original · Both modes","D’origine · Les deux modes"}},
        {"Perfecto · Original",new[]{"Perfect · Original","Parfait · D’origine"}},
        {"Aplicando   ·   ",new[]{"Applying   ·   ","Application   ·   "}},
        {"Confirmado   ·   ",new[]{"Confirmed   ·   ","Confirmé   ·   "}},
        {"Cierra los demás juegos de FromSoftware para activar FXR.",new[]{"Close other FromSoftware games to enable FXR.","Fermez les autres jeux FromSoftware pour activer FXR."}},
        {"Falta FXR en %LocalAppData%\\ParryLive\\FXR.",new[]{"FXR missing in %LocalAppData%\\ParryLive\\FXR.","FXR absent de %LocalAppData%\\ParryLive\\FXR."}},
        {"Conectando con FXR   ·   Vuelve al juego",new[]{"Connecting to FXR   ·   Return to the game","Connexion à FXR   ·   Revenez au jeu"}},
        {"Esperando a FXR   ·   Comprueba que la partida esté cargada",new[]{"Waiting for FXR   ·   Load your save","En attente de FXR   ·   Chargez votre partie"}},
        {"Reintentando   ·   ",new[]{"Retrying   ·   ","Nouvel essai   ·   "}},
        {"Sekiro está ocupado",new[]{"Sekiro is busy","Sekiro est occupé"}},
        {"Guardar mezcla",new[]{"Save blend","Enregistrer"}},
        {"Mi colección",new[]{"My collection","Ma collection"}},
        {"Mezcla ",new[]{"Blend ","Mélange "}},
        {"Guardar",new[]{"Save","Enregistrer"}},
        {"Pack nuevo o existente",new[]{"New or existing pack","Pack nouveau ou existant"}},
        {"Nombre de la variante",new[]{"Variant name","Nom de la variante"}},
        {"Escribe un nombre propio para el pack y para la variante.",new[]{"Enter a custom pack and variant name.","Nommez le pack et la variante."}},
        {"¿Actualizar esta variante?",new[]{"Update this variant?","Mettre à jour cette variante ?"}},
        {"Escribe seis dígitos hexadecimales, por ejemplo #FF3949.",new[]{"Enter six hex digits, e.g. #FF3949.","Entrez six chiffres hexadécimaux, par exemple #FF3949."}},
        {"Color incompleto",new[]{"Incomplete color","Couleur incomplète"}},
        {"Paleta de desvíos",new[]{"Deflect palette","Palette de parade"}},
        {"Colores",new[]{"Colors","Couleurs"}},
        {"Dúos",new[]{"Duos","Duos"}},
        {"Mis packs",new[]{"My packs","Mes packs"}},
        {"Elige dos tonos y pulsa Guardar mezcla para crear tu primer pack.",new[]{"Pick two colors and click Save blend to create your first pack.","Choisissez deux tons et cliquez sur Enregistrer pour créer un pack."}},
        {"Taller de Sangre",new[]{"Blood workshop","Atelier du sang"}},
        {"Taller de Viento",new[]{"Wind workshop","Atelier du vent"}},
        {"Taller de color · Viento",new[]{"Wind color workshop","Atelier couleur · Vent"}},
        {"Taller de color · Sangre",new[]{"Blood color workshop","Atelier couleur · Sang"}},
        {"Taller de color",new[]{"Color workshop","Atelier couleur"}},
        {"Solo se modifica el viento",new[]{"Only wind changes","Seul le vent change"}},
        {"Solo se modifica la sangre",new[]{"Only blood changes","Seul le sang change"}},
        {"Elige una capa y ajusta su tono",new[]{"Pick a layer and adjust its color","Choisissez la couche et sa teinte"}},
        {"Color",new[]{"Color","Couleur"}},
        {"Halo",new[]{"Halo","Halo"}},
        {"Destello",new[]{"Flash","Éclair"}},
        {"Anillo",new[]{"Ring","Anneau"}},
        {"Chispas",new[]{"Sparks","Étincelles"}},
        {"Aplicar",new[]{"Apply","Appliquer"}},
        {"Restaurar todos los efectos",new[]{"Reset all effects","Rétablir tous les effets"}},
        {"F2   Abrir menú",new[]{"F2   Open menu","F2   Ouvrir le menu"}},
        {"Cerrar",new[]{"Close","Fermer"}},
        {"F2 cerrar   ·   Clic para elegir",new[]{"F2 close   ·   Click to select","F2 fermer   ·   Cliquer pour choisir"}},
        {"Atajo ocupado",new[]{"Shortcut in use","Raccourci utilisé"}},
        {"Avisos activos",new[]{"Alerts on","Alertes actives"}},
        {"Avisos ocultos",new[]{"Alerts off","Alertes masquées"}},
        {"No se pudieron leer los ajustes. ",new[]{"Could not read settings. ","Lecture des réglages impossible. "}},
        {"Falta el recurso ",new[]{"Missing resource ","Ressource manquante "}},
        {"Conexión cerrada.",new[]{"Connection closed.","Connexion fermée."}},
        {"Respuesta demasiado larga.",new[]{"Response too large.","Réponse trop longue."}},
        {"FXR no pudo confirmar los colores.",new[]{"FXR could not confirm colors.","FXR n’a pas confirmé les couleurs."}},
        {"Faltan efectos por confirmar.",new[]{"Some effects are unconfirmed.","Effets en attente de confirmation."}},
        {"Se necesita el servicio de recarga de Sekiro.",new[]{"Sekiro reload service required.","Service de rechargement de Sekiro requis."}},
        {"Versión FXR distinta ",new[]{"FXR version mismatch ","Version FXR différente "}},
        {"Efecto pendiente ",new[]{"Pending effect ","Effet en attente "}},
        {"Color pendiente ",new[]{"Pending color ","Couleur en attente"}},
    };
    static string Tr(string key){
        string[] pair;
        return language==1||!words.TryGetValue(key,out pair)?key:pair[language==0?0:1];
    }
    readonly ComboBox languagePicker=new ComboBox();
    void SetupLanguages(){
        var box=languagePicker;
        box.DropDownStyle=ComboBoxStyle.DropDownList;
        box.FlatStyle=FlatStyle.Flat;box.BackColor=Color.FromArgb(42,38,33);box.ForeColor=Gold;
        box.SetBounds(258,18,132,28);
        box.Items.AddRange(languages);
        box.SelectedIndex=language;
        box.AccessibleName="Language / Idioma / Langue";
        box.SelectedIndexChanged+=delegate{
            if(box.SelectedIndex<0)return;
            language=box.SelectedIndex;
            pendingNotice=-1;toast.Hide();
            status=gamePid==0?Tr("Esperando a Sekiro   ·   Vista previa disponible"):active==selected?Tr("Confirmado   ·   ")+Title(selected):Tr("Buscando Sekiro…");
            Save();Invalidate();
        };
        Controls.Add(box);
    }
    static readonly Color Ivory=Color.FromArgb(245,233,206), Gold=Color.FromArgb(221,177,106), Ash=Color.FromArgb(179,176,166);
    static readonly string Settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ParryLive","settings.txt");
    static void LabelAt(Graphics g,string text,int x,int y,float size,Color color,bool serif=false){
        using(var font=new Font(serif?"Georgia":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))g.DrawString(text,font,brush,x,y);
    }
    static void Dot(Graphics g,Color c,int x,int y,int r){
        using(var b=new SolidBrush(c))g.FillEllipse(b,x-r,y-r,2*r,2*r);
    }
    static void Stroke(Graphics g,Color c,float width,float x,float y,float a,float b){
        using(var pen=new Pen(c,width))g.DrawLine(pen,x,y,a,b);
    }
    public sealed class Combination {
        public string[][] Overrides {get;set;} public string[] PerfectDraft {get;set;} public string Flash {get;set;}
        public string Sparks {get;set;}
        public bool OriginalPerfect {get;set;}
        public int BloodPreset {get;set;} public int WindPreset {get;set;} public string BloodGlow {get;set;} public string WindGlow {get;set;} public string Blood {get;set;} public string Wind {get;set;} public bool ExtrasUsed {get;set;}
        public bool Enabled {get;set;}
        public bool Linked {get;set;}
        public int[] Perfect {get;set;}
        public int[] Normal {get;set;}
        public Combination(){
            Overrides=new string[4][];PerfectDraft=new[]{"Rojo","Rojo"};Flash="Azul"; Sparks="Blanco";
            Perfect=Defaults();Normal=Defaults();
        }
        public static int[] Defaults(){return new[]{100,100,100,100,100};}
        public bool Valid(){
            if(Perfect==null||Normal==null||Perfect.Length!=5||Normal.Length!=5)return false;
            if(Perfect.Concat(Normal).Any(n=>n<0||n>200))return false;
            if(Overrides==null||Overrides.Length!=4)return false;try{foreach(var pair in Overrides.Concat(new[]{PerfectDraft}))if(pair!=null){if(pair.Length!=2)return false;PaintColor(pair[0]);PaintColor(pair[1]);}PaintColor(Flash);PaintColor(Sparks);return true;}catch{return false;}
        }
    }
    static readonly string OptionsFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ParryLive","combination.json");
    static readonly Dictionary<string,int[][]> Channels=Json.Deserialize<Dictionary<string,int[][]>>(Encoding.UTF8.GetString(Resource("channels.json")));
    static Combination options=new Combination();
    static bool restoreNormal;
    static double[] Tint(string key){
        if(!key.StartsWith("#")){
            var data=Resource(key+"30202.fxr");
            int p=Channels["30202"].First(row=>row[1]==1)[0];
            return new double[]{BitConverter.ToSingle(data,p),BitConverter.ToSingle(data,p+4),BitConverter.ToSingle(data,p+8)};
        }
        var c=PaintColor(key);
        return new[]{c.R,c.G,c.B}.Select(v=>Math.Pow(v/255.0,2.2)).ToArray();
    }
    static double[] WindTint(string key){
        var c=PaintColor(key);
        var rgb=new[]{c.R,c.G,c.B}.Select(v=>Math.Pow(v/255.0,1.35)).ToArray();
        double peak=rgb.Max();
        return rgb.Select(v=>Math.Min(1.0,(v*.90+peak*.10)*1.12)).ToArray();
    }
    static byte[] Tune(byte[] bytes,int[] controls,string flash,string sparks){
        if(flash==null && controls.All(x=>x==100))return bytes;
        int id=BitConverter.ToInt32(bytes,12);
        var colors=flash==null?null:id==30200?new[]{WindTint(flash),WindTint(sparks)}:new[]{Tint(flash),Tint(sparks)};
        foreach(var field in Channels[id.ToString()]){
            int p=field[0],kind=field[1];
            double[] rgb={BitConverter.ToSingle(bytes,p),BitConverter.ToSingle(bytes,p+4),BitConverter.ToSingle(bytes,p+8)};
            if(colors!=null){
                int channel=kind==2?(rgb[1]>.6?0:1):kind;
                double peak=rgb.Max();
                for(int j=0;j<3;j++)rgb[j]=colors[channel][j]*peak;
            }
            double luma=rgb[0]*.213+rgb[1]*.715+rgb[2]*.072;
            double gain=controls[0]*.01*(kind==2?controls[3]*.01:kind==0?controls[4]*.01:1);
            for(int j=0;j<3;j++){
                double saturated=luma+(rgb[j]-luma)*controls[2]*.01;
                double contrast=(saturated-.18)*controls[1]*.01+.18;
                float value=(float)Math.Min(8,Math.Max(0,contrast*gain));
                BitConverter.GetBytes(value).CopyTo(bytes,p+4*j);
            }
        }
        return bytes;
    }
    static string[] Payload(int i){
        var ring=i==Draft?options.PerfectDraft[0]:Items[i][2];var sparks=i==Draft?options.PerfectDraft[1]:Items[i][3];
        var data=options.OriginalPerfect?new List<byte[]>{Resource("Original30202.fxr"),Resource("Original30204.fxr"),Resource("Original252001.fxr")}:new List<byte[]>{
            Tune(Mix(ring,30202),options.Perfect,null,null),
            Tune(Mix(ring,30204),options.Perfect,null,null),
            Tune(Mix(sparks,252001),options.Perfect,null,null)
        };
        if(HasNormal||restoreNormal||options.OriginalPerfect){
            for(int id=201001;id<=201004;id++){
                var bytes=Resource("Normal"+id+".fxr");
                                var pair=options.Overrides[id-201001];
                if(pair!=null)Tune(bytes,options.Normal,pair[0],pair[1]);
                else if(options.Enabled&&!(options.Linked&&options.OriginalPerfect))Tune(bytes,options.Normal,options.Linked?ring:options.Flash,options.Linked?sparks:options.Sparks);
                else Tune(bytes,options.Normal,null,null);
                data.Add(bytes);
            }
            data.Add(Resource("Normal201000.fxr"));
        }
        foreach(int id in new[]{300240,300073}){
            var tool=Resource("Extra"+id+".fxr");
            if(!options.OriginalPerfect)Tune(tool,options.Perfect,sparks,sparks);
            data.Add(tool);
        }
        if(options.ExtrasUsed){
            var wind=Resource("Extra30200.fxr");
            if(options.Wind!=null)Tune(wind,Combination.Defaults(),options.Wind,options.WindGlow??options.Wind);
            data.Add(wind);
            // Clear previous experimental overrides in an already running game.
            foreach(int id in new[]{30201,253001,30302,30305})data.Add(Resource("Extra"+id+".fxr"));
            foreach(int id in new[]{220001,220502,220503,220505,220507,220508,220509,220510,220605,222001,222505,229001,229500,229502,300001,300011,300021}){
                var blood=Resource("Extra"+id+".fxr");
                if(options.Blood!=null)Tune(blood,Combination.Defaults(),options.Blood,options.BloodGlow??options.Blood);
                data.Add(blood);
            }
        }
        return data.Select(bytes=>Convert.ToBase64String(bytes)).ToArray();
    }
    bool normalMode,advanced,others,windShop;
    int sizeIndex,adjusting=-1;
    static readonly string[] Sizes={"General","S / M","L","LL","LLL"};
    static readonly string[] SizeLabels={"General","S/M · Menor","L · Grande","LL · Extra","LLL · Máx."};
    static readonly string[] Description={
        "Aplica el color a todos los tamaños.",
        "Pequeño y mediano comparten las chispas.",
        "L   ·   Impacto visual grande.",
        "LL   ·   Impacto visual extragrande.",
        "LLL   ·   El mayor destello de bloqueo."
    };
    static readonly string[] SettingsNames={"Brillo","Contraste","Saturación","Resplandor","Luz del impacto"};
    static readonly string[] Hints={"Intensidad del efecto","Diferencia entre luces y sombras","Intensidad de los colores","Halo alrededor del destello","Iluminación del choque"};
    static Rectangle ModeBox(int i){return new Rectangle(10+i*98,606,94,39);}
    static Rectangle SizeBox(int i){return new Rectangle(430+i*113,12,108,38);}
    readonly Rectangle resetBox=new Rectangle(16,553,184,37),linkBox=new Rectangle(207,553,185,37);
    readonly Rectangle defaultBox=new Rectangle(438,537,182,40),returnBox=new Rectangle(803,537,184,40);
    static Rectangle Rail(int i){return new Rectangle(442,155+i*78,515,22);}
    int[] ControlsForMode{get{return normalMode?options.Normal:options.Perfect;}}
    static string[] PerfectPair(){
        return perfectIndex==Draft?options.PerfectDraft:new[]{Items[perfectIndex][2],Items[perfectIndex][3]};
    }
    static int perfectIndex;
    static string[] PairFor(int size){
        if(size>0&&options.Overrides[size-1]!=null)return options.Overrides[size-1];
        if(!options.Enabled||options.Linked&&options.OriginalPerfect)return null;
        return options.Linked?PerfectPair():new[]{options.Flash,options.Sparks};
    }
    static bool HasNormal{get{return options.Enabled||options.Overrides.Any(pair=>pair!=null)||options.Normal.Any(v=>v!=100);}}
    int Matching(string[] pair){
        for(int i=0;i<Draft;i++)if(Items[i][2]==pair[0]&&Items[i][3]==pair[1])return i;
        Items[Draft][2]=pair[0];Items[Draft][3]=pair[1];return Draft;
    }
    static Rectangle SourceBox(int j){return new Rectangle(430+j*282,12,275,40);}
    string BaseTone {get{return windShop?options.Wind:options.Blood;}}
    string GlowTone {get{return (windShop?options.WindGlow:options.BloodGlow)??BaseTone;}}
    int Highlight {get{return edit;}}
    string[][] drafts=new string[2][];
    int[] shopSlots={2,2};
    void Workshop(bool wind){
        int n=windShop?1:0;
        shopSlots[n]=slot;
        drafts[n]=edit==Draft?new[]{Items[Draft][2],Items[Draft][3]}:null;
        windShop=wind;slot=shopSlots[wind?1:0];ShowSelection();
    }
    void ShowSelection(){
        perfectIndex=selected;
        if(others){
            var draft=drafts[windShop?1:0];
            int i=(windShop?options.WindPreset:options.BloodPreset)-1;
            string original=windShop?"#FFFFFF":"#891E20";
            if(draft==null&&i>=0&&i<Draft&&Hex(Tone(i,2))==BaseTone&&Hex(Tone(i,3))==GlowTone)edit=i;
            else{
                edit=Draft;
                Items[Draft][2]=draft==null?BaseTone??original:draft[0];
                Items[Draft][3]=draft==null?GlowTone??original:draft[1];
            }
        }else if(normalMode){
            var pair=PairFor(sizeIndex);
            edit=Matching(pair??new[]{"#FFB475","#FF803F"});
        }else edit=selected==Draft?Matching(options.PerfectDraft):selected;
        OpenItem(edit);
        packs.Visible=!advanced&&tab==3&&packs.Items.Count>0;
        PickSlot(slot);Replay();Invalidate();
    }
    void StoreOptions(){
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(OptionsFile));
            File.WriteAllText(OptionsFile+".tmp",Json.Serialize(options));
            if(File.Exists(OptionsFile))File.Replace(OptionsFile+".tmp",OptionsFile,null);
            else File.Move(OptionsFile+".tmp",OptionsFile);
        }catch(Exception error){MessageBox.Show(this,error.Message,Tr("Guardar ajustes"));}
    }
    void Commit(){
        StoreOptions();
        revision++;active=-1;pendingNotice=-1;toast.Hide();attempts=0;
        nextTry=DateTime.MinValue;Replay();Invalidate();Sync();
    }
    void ChooseNormal(int index){
        var pair=new[]{Items[index][2],Items[index][3]};
        if(sizeIndex==0){
            options.Overrides=new string[4][];options.Enabled=true;options.Linked=false;
            options.Flash=pair[0];options.Sparks=pair[1];
        }else options.Overrides[sizeIndex-1]=pair;
        edit=index;OpenItem(index);PickSlot(slot);Commit();
    }
    void ResetNormal(){
        if(sizeIndex==0){
            options.Enabled=false;options.Linked=false;options.Normal=Combination.Defaults();
            options.Overrides=new string[4][];
        }else options.Overrides[sizeIndex-1]=null;
        restoreNormal=true;ShowSelection();Commit();
    }
    readonly Rectangle originalBox=new Rectangle(699,580,287,30);
    void RestoreOriginal(){
        options=new Combination{ExtrasUsed=options.ExtrasUsed,OriginalPerfect=true,PerfectDraft=new[]{"#FFB475","#FF803F"}};
        drafts=new string[2][];selected=perfectIndex=Draft;sizeIndex=0;
        Matching(options.PerfectDraft);SetLogo(Draft);ShowSelection();Save();restoreNormal=true;Commit();
    }
    void SwitchMode(int which){
        others=which==3;
        if(which==2)advanced=!advanced;
        else{if(which==1&&!normalMode)sizeIndex=0;normalMode=which==1;advanced=false;}
        ShowSelection();
    }
    void DrawMode(Graphics g){
        string title=(normalMode?PairFor(sizeIndex)==null:options.OriginalPerfect)&&edit==Draft&&Items[Draft][2]=="#FFB475"&&Items[Draft][3]=="#FF803F"?Tr("Original"):Title(edit);
        if(normalMode&&edit==Draft&&title!=Tr("Original"))title=Tr("Personalizado");
        if(others&&edit==Draft)title=BaseTone==null&&Items[Draft][2]==(windShop?"#FFFFFF":"#891E20")&&Items[Draft][2]==Items[Draft][3]?Tr("Original"):Tr("Personalizado");
        Stamp(g,Tone(edit,2),Tone(edit,3),54,452,34);
        TextRenderer.DrawText(g,title,headline,new Rectangle(96,415,302,47),Ivory,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        string sub=others?(windShop?Tr("Otros  /  Viento"):Tr("Otros  /  Sangre")):normalMode?"Normal  /  "+Tr(Sizes[sizeIndex]):Tr("Parry perfecto");
        LabelAt(g,sub,98,460,15,Gold);
        if(others){
            Center(g,windShop?Tr("Salto sobre el enemigo · Experimental"):Tr("Sangre general"),new Rectangle(4,486,400,29),Ivory);
            if(windShop)Center(g,Tr("Puede afectar también al Mikiri."),new Rectangle(4,513,400,30),Ash);
            else Center(g,Tr("Golpes, ejecuciones y sangre de cada zona"),new Rectangle(4,513,400,30),Ash);
            PanelText(g,resetBox,windShop?Tr("Viento original"):Tr("Sangre original"),hover==135);
            PanelText(g,linkBox,windShop?Tr("Ir a Sangre"):Tr("Ir a Viento"),hover==136);
        }else if(normalMode){
            Center(g,Tr(Description[sizeIndex]),new Rectangle(4,486,400,29),Ivory);
            string note=sizeIndex==0?Tr("Reemplaza los colores individuales."):options.Overrides[sizeIndex-1]==null?Tr("Usa el color general."):Tr("Color propio de esta variante.");
            Center(g,note,new Rectangle(4,513,400,30),Ash);
            PanelText(g,resetBox,sizeIndex==0?Tr("Original normal"):Tr("Usar general"),hover==132);
            PanelText(g,linkBox,sizeIndex==0?(options.Linked?Tr("Desvincular"):Tr("Seguir al perfecto")):Tr("Copiar perfecto"),hover==133||(sizeIndex==0&&options.Linked));
        }else{
            Center(g,Tr("Haz clic en el paisaje para repetir el parry."),new Rectangle(0,495,408,32),Ash);
            Center(g,HasNormal?Tr("Bloqueo normal personalizado"):Tr("Bloqueo normal original"),new Rectangle(0,545,408,32),Gold);
        }
        PanelText(g,ModeBox(0),Tr("Perfecto"),!others&&!normalMode&&!advanced||hover==130);
        PanelText(g,ModeBox(1),"Normal",normalMode&&!advanced||hover==131);
        PanelText(g,ModeBox(2),Tr("Otros"),others||hover==144);
        PanelText(g,ModeBox(3),Tr("Avanzado"),advanced||hover==134);
    }
    void DrawAdvanced(Graphics g){
        
        LabelAt(g,Tr("Ajustes avanzados"),432,20,28,Ivory,true);
        for(int i=0;i<2;i++)PanelText(g,new Rectangle(436+279*i,66,273,36),i==0?Tr("Parry perfecto"):Tr("Bloqueo normal"),normalMode==(i==1));
        for(int k=0;k<5;k++){
            var rect=Rail(k);
            int value=ControlsForMode[k];
            LabelAt(g,Tr(SettingsNames[k]),438,rect.Y-29,17,Ivory);
            LabelAt(g,Tr(Hints[k]),632,rect.Y-26,13,Ash);
            LabelAt(g,value+" %",927,rect.Y-30,15,Gold);
            int y=rect.Y+11,x=rect.X+(int)(rect.Width*value/200.0);
            Stroke(g,Color.FromArgb(78,69,60),4,rect.X,y,rect.Right,y);
            Stroke(g,Gold,4,rect.X,y,x,y);
            Stroke(g,Ash,1,rect.X+rect.Width/2,y-6,rect.X+rect.Width/2,y+6);
            Dot(g,Ivory,x,y,7);Dot(g,Color.Sienna,x,y,4);
        }
        Center(g,Tr("Suelta el deslizador para aplicar. El centro equivale al 100 %."),new Rectangle(429,492,563,30),Ash);
        PanelText(g,defaultBox,Tr("Restablecer"),hover==143);PanelText(g,returnBox,Tr("Volver a colores"),true);
        Center(g,status,new Rectangle(426,601,578,40),Gold);
    }
    void Slide(int x){
        var rect=Rail(adjusting);
        ControlsForMode[adjusting]=Math.Max(0,Math.Min(200,(int)Math.Round((x-rect.X)*200.0/rect.Width)));
        Invalidate(new Rectangle(424,105,585,395));
    }
    int MenuHit(Point p){
        for(int j=0;j<4;j++)if(ModeBox(j).Contains(p))return j==2?144:j==3?134:130+j;
        if(others&&resetBox.Contains(p))return 135;
        if(others&&linkBox.Contains(p))return 136;
        if(normalMode&&resetBox.Contains(p))return 132;
        if(normalMode&&linkBox.Contains(p))return 133;
        if(p.X<408)return 100;
        if(advanced){
            if(returnBox.Contains(p))return 134;
            
            if(defaultBox.Contains(p))return 143;
            for(int j=0;j<2;j++)if(new Rectangle(436+279*j,66,273,36).Contains(p))return 140+j;
            for(int j=0;j<5;j++)if(Rectangle.Inflate(Rail(j),10,6).Contains(p))return 150+j;
            return -1;
        }
        if(others)for(int j=0;j<2;j++)if(SourceBox(j).Contains(p))return 145+j;
        if(normalMode)for(int j=0;j<5;j++)if(SizeBox(j).Contains(p))return 160+j;
        return -2;
    }
    void MenuClick(int h,Point p){
        if(h==130||h==131||h==134)SwitchMode(h==134?2:h-130);
        else if(h==132)ResetNormal();
        else if(h==133){
            var pair=PerfectPair();
            if(sizeIndex==0){
                options.Overrides=new string[4][];options.Enabled=true;options.Linked=!options.Linked;
                options.Flash=pair[0];options.Sparks=pair[1];
            }else options.Overrides[sizeIndex-1]=pair;
            ShowSelection();Commit();
        }else if(h==140||h==141){normalMode=h==141;ShowSelection();}
        else if(h==144)SwitchMode(3);
        else if(h==145||h==146||h==136)Workshop(h==136?!windShop:h==146);
        else if(h==135){
            if(!windShop){options.Blood=options.BloodGlow=null;options.BloodPreset=0;}
            else{options.Wind=options.WindGlow=null;options.WindPreset=0;}
            drafts[windShop?1:0]=null;
            options.ExtrasUsed=true;ShowSelection();Commit();
        }
        else if(h==143){if(normalMode){options.Normal=Combination.Defaults();restoreNormal=true;}else options.Perfect=Combination.Defaults();Commit();}
        else if(h>=160){sizeIndex=h-160;ShowSelection();}
        else if(h>=150){adjusting=h-150;Capture=true;Slide(p.X);}
    }

    const int Factory=22;
    static readonly string Library=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ParryLive","packs.json");
    static readonly string[] Groups={"Colores","Duos","Eclipse"};
    static string[][] LoadItems(){
        var entries=Json.Deserialize<string[][]>(Encoding.UTF8.GetString(Resource("list.json"))).ToList();
        entries.Add(new[]{"Colores","Rosa","Rosa","Rosa"});
        if(File.Exists(Library)){
            var custom=Json.Deserialize<string[][]>(File.ReadAllText(Library));
            foreach(var row in custom){
                if(row.Length!=4||row[2]==null||row[3]==null)throw new InvalidDataException(Tr("Pack inválido"));
                PaintColor(row[2]);PaintColor(row[3]);
                entries.Add(row);
            }
        }
        entries.Add(new[]{"Borrador","Mi mezcla","#FF3949","#FFC64D"});
        return entries.ToArray();
    }
    static string[][] Items=LoadItems();
    static int Draft{get{return Items.Length-1;}}
    static Color PaintColor(string key){
        return ColorTranslator.FromHtml(key.StartsWith("#")?key:"#"+Swatches[Array.IndexOf(Names,key)]);
    }
    static string Hex(Color c){return "#"+(c.ToArgb()&0xffffff).ToString("X6");}
    static byte[] Mix(string color,int id){
        if(!color.StartsWith("#"))return Resource(color+id+".fxr");
        if(color=="#000000")return Resource("Negro"+id+".fxr");
        var c=PaintColor(color);
        var channels=new[]{c.R,c.G,c.B}.Select(v=>Math.Pow(v/255.0,2.2)).ToArray();
        byte[] blue=Resource("Azul"+id+".fxr"),green=Resource("Verde"+id+".fxr");
        int count=0;
        for(int p=0;p<blue.Length;p+=4){
            if(BitConverter.ToInt32(blue,p)==BitConverter.ToInt32(green,p))continue;
            double scale=BitConverter.ToSingle(blue,p+8);
            if(scale<.7||scale>1.3||Math.Abs(scale-BitConverter.ToSingle(green,p+4))>.0001)
                throw new InvalidDataException(Tr("Canal FXR inesperado."));
            for(int j=0;j<3;j++)BitConverter.GetBytes((float)(channels[j]*scale)).CopyTo(blue,p+4*j);
            p+=8;count++;
        }
        if(count!=(id==30202?52:id==30204?32:31))throw new InvalidDataException(Tr("FXR incompleto."));
        return blue;
    }
    static void Badge(Graphics g,int i,int x,int y){Enso(g,Tone(i,2),Tone(i,3),x,y,18);}
    // Build one dry-brush impression. Each sample stores coverage, pigment and ink density.
    sealed class InkPrint {
        const int Side=440;
        struct Fiber {
            public int offset;
            public byte opacity,shade,accent;
        }
        readonly List<Fiber> fibers=new List<Fiber>();
        readonly Dictionary<long,Bitmap> images=new Dictionary<long,Bitmap>();
        readonly Queue<long> order=new Queue<long>();
        static double Clamp(double x){return Math.Max(0,Math.Min(1,x));}
        static double Noise(double x){
            int k=(int)Math.Floor(x);
            double f=x-k;
            f=f*f*(3-2*f);
            return samples[k&4095]*(1-f)+samples[(k+1)&4095]*f;
        }
        static readonly double[] samples=MakeNoise();
        static double[] MakeNoise(){
            var random=new Random(67);
            return Enumerable.Range(0,4096).Select(i=>random.NextDouble()*2-1).ToArray();
        }
        public InkPrint(){
            var grain=new Random(293);
            for(int y=0;y<Side;y++)for(int x=0;x<Side;x++){
                const double inner=126,outer=207;
                double dx=x+.5-Side*.5,dy=y+.5-Side*.5;
                double distance=Math.Sqrt(dx*dx+dy*dy);
                if(distance<inner-.5||distance>outer+5)continue;
                double angle=Math.Atan2(dy,dx);
                double track=(distance-inner)/(outer-inner);
                double drift=2.1*Math.Sin(3*angle+track*3)+1.2*Math.Cos(7*angle-track)+.54*Math.Sin(16*angle+track*4);
                double bristle=distance+drift+.31*Math.Sin(31*angle);
                double hairs=Noise(bristle*1.52+180);
                double bunch=Noise(bristle*.30+70);
                double dry=Noise(12*Math.Cos(angle)+7*Math.Sin(4*angle)+Math.Floor(bristle)*41);
                double rough=grain.NextDouble();
                double pressure=.5+.5*Math.Cos(angle-3.52);
                double fringe=2*Noise(11*Math.Sin(angle)+4*Math.Cos(5*angle))+1.3*hairs+1.4*(rough-.5);
                double coverage=Clamp(distance-inner+.5)*Clamp((outer+fringe-distance+1.5)/3);
                double pigment=.57+.21*pressure+.24*bunch+.23*hairs+.25*dry+.42*(rough-.5);
                double edge=Math.Min(track,1-track);
                double streak=Clamp(1.0-edge*4.4);
                double ink=coverage*Clamp(pigment+.16-streak*.18);
                if(edge<.04)ink=Math.Max(ink,.52*coverage);
                if(ink<.015)continue;
                double accent=Clamp((.34-track)*7+.42*hairs+.32*dry+.25*bunch);
                fibers.Add(new Fiber{offset=y*Side+x,opacity=(byte)(ink*255),
                    shade=(byte)(255*Clamp(.78+.18*bunch+.21*rough+.11*hairs+.07*dry)),
                    accent=(byte)(255*accent)});
            }
        }
        public Bitmap ImageFor(Color ring,Color sparks){
            long key=((long)ring.ToArgb()<<32)|(uint)sparks.ToArgb();
            Bitmap image;
            if(images.TryGetValue(key,out image))return image;
            if(order.Count>=4){
                long oldest=order.Dequeue();
                images[oldest].Dispose();images.Remove(oldest);
            }
            var pixels=new int[Side*Side];
            foreach(var p in fibers){
                int weight=p.accent,main=255-weight;
                int shine=(255-p.shade)/4;
                int r=shine+(ring.R*main+sparks.R*weight)*p.shade/65025;
                int g=shine+(ring.G*main+sparks.G*weight)*p.shade/65025;
                int b=shine+(ring.B*main+sparks.B*weight)*p.shade/65025;
                pixels[p.offset]=(p.opacity<<24)|(r<<16)|(g<<8)|b;
            }
            image=new Bitmap(Side,Side,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var bits=image.LockBits(new Rectangle(0,0,Side,Side),System.Drawing.Imaging.ImageLockMode.WriteOnly,image.PixelFormat);
            try{Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);}finally{image.UnlockBits(bits);}
            images.Add(key,image);order.Enqueue(key);
            return image;
        }
    }
    static readonly InkPrint inkPrint=new InkPrint();
    static void Enso(Graphics g,Color outer,Color inner,int x,int y,float radius){
        var old=g.Save();
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.DrawImage(inkPrint.ImageFor(outer,inner),x-radius,y-radius,radius*2,radius*2);
        g.Restore(old);
    }
    static Color Tone(int i,int slot){return PaintColor(Items[i][slot]);}
    static string Title(int i){
        if(i==Draft)return Tr("Mi mezcla");
        if(i>=Factory)return Items[i][1];
        var name=Items[i][1].Split('-')[0].Trim().Replace("Fenix","Fénix");
        if(name.StartsWith("Negro y ")&&language!=1)return Tr("Negro")+" + "+Tr(Items[i][3]);
        return Tr(name);
    }
    readonly int[] background=new int[408*413],pixels=new int[408*413],inkData=new int[440*440];
    Bitmap lastInk;
    static readonly byte[] falloff=MakeFalloff();
    static byte[] MakeFalloff(){
        var values=new byte[65537];
        for(int i=0;i<values.Length;i++)values[i]=(byte)(255*(1-Math.Sqrt(i/65536.0)));
        return values;
    }
    static int Blend(int src,int dest,int a){
        uint front=(uint)src,back=(uint)dest;
        uint rb=0xFF00FF,weight=(uint)a;
        uint mixed=(((front&rb)*weight+(back&rb)*(256-weight))>>8)&rb;
        mixed|=((((front>>8)&255)*weight+((back>>8)&255)*(256-weight))&0xFF00);
        return (int)(0xFF000000|mixed);
    }
    void Light(Color c,int width,int height,int strength){
        if(strength<1)return;
        int paint=c.ToArgb(),opacity=Math.Min(256,strength);
        int start=Math.Max(-209,-width),end=Math.Min(199,width);
        for(int y=Math.Max(-241,-height);y<Math.Min(172,height);y++){
            int dy=y*256/height,offset=(241+y)*408+209;
            for(int x=start;x<end;x++){
                int dx=x*256/width,squared=dx*dx+dy*dy;
                if(squared>=65536)continue;
                int index=offset+x;
                pixels[index]=Blend(paint,pixels[index],falloff[squared]*opacity>>8);
            }
        }
    }
    void PaintInk(Color ring,Color spark,double seconds){
        if(seconds>=1.12)return;
        var ink=inkPrint.ImageFor(ring,spark);
        if(ink!=lastInk){
            var bits=ink.LockBits(new Rectangle(0,0,440,440),System.Drawing.Imaging.ImageLockMode.ReadOnly,ink.PixelFormat);
            try{Marshal.Copy(bits.Scan0,inkData,0,inkData.Length);}finally{ink.UnlockBits(bits);}
            lastInk=ink;
        }
        double decay=Math.Max(0,(seconds-.37)/.75);
        int opacity=(int)(256*(1-decay*decay*(3-2*decay)));
        int taps=seconds<.22?3:1;
        for(int sample=taps-1;sample>=0;sample--){
            double t=Math.Max(0,seconds-sample*.005);
            double travel=Math.Min(1,t/.30);
            double sweep=(2+357*travel*(2-travel))*Math.PI/180;
            double radius=169-111*Math.Exp(-10*t);
            int scale=(int)Math.Round(220*65536/radius);
            int extent=(int)radius;
            int alpha=sample==0?opacity:opacity/(sample+3);
            double end=65*Math.PI/180+sweep;
            double ex=Math.Cos(end),ey=Math.Sin(end);
            for(int y=-extent;y<extent;y++){
                int v=220+((y*scale)>>16);
                if((uint)v>=440)continue;
                int pos=(241+y)*408+209;
                for(int x=-extent;x<extent;x++){
                    int u=220+((x*scale)>>16);
                    if((uint)u>=440)continue;
                    int src=inkData[v*440+u];
                    if(src==0)continue;
                    if(travel<1){
                        bool afterStart=.422618*y>=.906308*x;
                        bool beforeEnd=ey*x>=ex*y;
                        if(sweep<Math.PI?!(afterStart&&beforeEnd):!(afterStart||beforeEnd))continue;
                    }
                    int i=pos+x;
                    pixels[i]=Blend(src,pixels[i],(int)((uint)src>>24)*alpha>>8);
                }
            }
        }
    }
    
    Color PreviewTone(Color color,int[] levels){
        double light=.213*color.R+.715*color.G+.072*color.B;
        Func<double,int> adjust=component=>{
            double channel=light+(component-light)*levels[2]/100.0;
            double corrected=(channel-46)*levels[1]/100.0+46;
            return (int)Math.Max(0,Math.Min(255,corrected*Math.Sqrt(levels[0]/100.0)));
        };
        return Color.FromArgb(adjust(color.R),adjust(color.G),adjust(color.B));
    }
    void Burst(Graphics g,double t){
        var levels=ControlsForMode;Color ring=PreviewTone(Tone(edit,2),levels),spark=PreviewTone(Tone(edit,3),levels);
        Array.Copy(background,pixels,pixels.Length);
        if(t<=1.3){
            double fade=Math.Exp(-4*t),flash=Math.Exp(-11*t);
            int size=(int)((12+158*(1-Math.Exp(-7*t)))*1.35);
            Light(ring,size,size,(int)(115*fade*levels[3]/100));
            if(!normalMode)PaintInk(ring,spark,t);
            Light(ring,260,20,(int)(245*fade*levels[3]/100));
            Light(spark,195,5,(int)(255*fade*levels[3]/100));
            Light(spark,86,86,(int)(255*fade*levels[3]/100));
            Light(Color.White,51,51,(int)(500*flash*levels[4]/100));
            Light(Color.White,135,3,(int)(540*flash*levels[4]/100));
        }
        var bits=frameBuffer.LockBits(AnimationArea,System.Drawing.Imaging.ImageLockMode.WriteOnly,frameBuffer.PixelFormat);
        try{Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);}finally{frameBuffer.UnlockBits(bits);}
        using(var canvas=Graphics.FromImage(frameBuffer)){
            LabelAt(canvas,"P A R R Y   L I V E",26,24,16,Ivory);
            canvas.SmoothingMode=SmoothingMode.AntiAlias;
            canvas.TranslateTransform(209,241);
            if(t<1.2)Sparks(canvas,t,spark);
        }
        g.DrawImageUnscaled(frameBuffer,0,0);
    }
    void Sparks(Graphics g,double t,Color spark){
        var rng=new Random(124);
        using(var trail=new Pen(spark,4))
        using(var core=new Pen(spark,1)){
            for(int i=0;i<(normalMode?48+sizeIndex*16:148);i++){
                double angle=rng.NextDouble()*Math.PI*2;
                if(i%3==0)angle=.62+(i%2)*Math.PI+rng.NextDouble()*.54;
                double speed=120+920*rng.NextDouble(),life=.23+.91*rng.NextDouble();
                double age=t-rng.NextDouble()*.041;
                double exposure=.009+.039*rng.NextDouble();
                if(age<0||age>=life)continue;
                double tail=Math.Max(0,age-exposure);
                double dx=speed*Math.Cos(angle),dy=speed*Math.Sin(angle);
                double head=(1-Math.Exp(-3*age))/3,back=(1-Math.Exp(-3*tail))/3;
                float x=(float)(dx*head),y=(float)(dy*head+202*age*age);
                float a=(float)(dx*back),b=(float)(dy*back+202*tail*tail);
                int alpha=(int)(255*Math.Pow(1-age/life,1.3));
                trail.Color=Color.FromArgb(alpha/8,spark);
                g.DrawLine(trail,x,y,a+.4f*(a-x),b+.4f*(b-y));
                core.Color=Color.FromArgb(alpha/2,spark);
                core.Width=i%4==0?1.9f:1.1f;
                g.DrawLine(core,x,y,a,b);
                core.Color=Color.FromArgb(alpha,spark);
                g.DrawLine(core,x,y,x+.45f*(a-x),y+.45f*(b-y));
            }
        }
    }

    sealed class Notice:Form{
        int index;
        readonly System.Windows.Forms.Timer fade=new System.Windows.Forms.Timer{Interval=40};
        readonly Stopwatch time=new Stopwatch();
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20|0x80000;return p;}
        }
        public Notice(){
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
            StartPosition=FormStartPosition.Manual;ClientSize=new Size(382,70);
            BackColor=Color.FromArgb(21,21,21);DoubleBuffered=true;
            fade.Tick+=delegate{
                double age=time.Elapsed.TotalSeconds;
                if(age>1.85){fade.Stop();Hide();}
                else Opacity=Math.Min(.96,(1.86-age)*2.5);
            };
        }
        string noticeTitle;
        public void Flash(int i,IntPtr window,string caption){noticeTitle=caption;
            var bounds=Screen.FromHandle(window).Bounds;
            Location=new Point(bounds.Right-Width-34,bounds.Top+38);
            index=i;Opacity=.96;time.Restart();Invalidate();Show();fade.Start();
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            Stroke(g,Gold,3,1,0,1,Height);Badge(g,index,29,35);
            LabelAt(g,"P A R R Y   L I V E     /     "+(index+1).ToString("00"),53,10,11,Gold);
            LabelAt(g,noticeTitle,51,27,20,Ivory,true);
        }
        protected override void Dispose(bool disposing){if(disposing)fade.Dispose();base.Dispose(disposing);}
    }
    readonly Notice toast=new Notice();
    readonly Stopwatch animation=Stopwatch.StartNew();
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr CreateWaitableTimerEx(IntPtr attributes,string name,uint flags,uint access);
    [DllImport("kernel32.dll")]
    static extern bool SetWaitableTimer(IntPtr timer,ref long due,int repeat,IntPtr callback,IntPtr context,bool resume);
    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);

    const double FrameRate=144;
    static readonly Rectangle AnimationArea=new Rectangle(0,0,408,413);
    volatile int sequence;
    int awaitingPaint;
    void Replay(){
        int ticket=++sequence;
        if(WindowState==FormWindowState.Minimized||!Visible)return;
        animation.Restart();
        Invalidate(AnimationArea);
        Task.Run(()=>ScheduleFrames(ticket));
    }
    readonly Bitmap frameBuffer=new Bitmap(408,413,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
    void RenderFrame(){
        using(var window=CreateGraphics()){
            if(padVisible){
                window.ExcludeClip(new Rectangle(8,351,392,58));
                window.ExcludeClip(Rectangle.Inflate(languagePicker.Bounds,5,5));
            }
            Burst(window,animation.Elapsed.TotalSeconds);
        }
    }
    void ScheduleFrames(int ticket){
        // A one-shot high resolution wait keeps the thread asleep between deadlines.
        IntPtr timer=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x100002);
        try{
            while(ticket==sequence){
                double now=animation.Elapsed.TotalSeconds;
                double deadline=(Math.Floor(now*FrameRate)+1)/FrameRate;
                long due=-Math.Max(1L,(long)((deadline-now)*10000000));
                if(timer!=IntPtr.Zero && SetWaitableTimer(timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false))
                    WaitForSingleObject(timer,20);
                else Thread.Sleep(7);
                if(ticket!=sequence)return;
                bool last=animation.Elapsed.TotalSeconds>=1.30;
                if(Interlocked.Exchange(ref awaitingPaint,1)==0){
                    try{
                        BeginInvoke((MethodInvoker)delegate{
                            try{
                                if(ticket==sequence && !IsDisposed && WindowState!=FormWindowState.Minimized){
                                    RenderFrame();

                                }
                            }finally{Interlocked.Exchange(ref awaitingPaint,0);}
                        });
                    }catch(InvalidOperationException){Interlocked.Exchange(ref awaitingPaint,0);return;}
                    if(last)return;
                }
            }
        }finally{if(timer!=IntPtr.Zero)CloseHandle(timer);}
    }
    static Bitmap Logo(int index){
        Bitmap texture=inkPrint.ImageFor(index<0?Color.White:Tone(index,2),index<0?Color.White:Tone(index,3));
        using(var large=new Bitmap(96,96)){
            using(var g=Graphics.FromImage(large)){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.DrawImage(texture,0,0,96,96);
            }
            for(int y=0;y<96;y++)for(int x=0;x<96;x++){
                var pixel=large.GetPixel(x,y);
                if(pixel.A==0)continue;
                Color pigment=index<0?Hue(Math.Atan2(y-47.5,x-47.5),.86,1):pixel;
                int edge=pigment.GetBrightness()<.12f?44:0;
                large.SetPixel(x,y,Color.FromArgb(Math.Min(255,pixel.A*3/2),pigment.R+edge,pigment.G+edge,pigment.B+edge));
            }
            var result=new Bitmap(48,48);
            using(var g=Graphics.FromImage(result)){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.DrawImage(large,0,0,48,48);
            }
            return result;
        }
    }
    Icon liveIcon;
    string iconKey;
    void SetLogo(int index){
        string key=index<0?"rainbow":Items[index][2]+"/"+Items[index][3];
        if(iconKey==key)return;
        using(var bmp=Logo(index)){
            IntPtr handle=bmp.GetHicon();
            try{
                var old=liveIcon;
                using(var temp=Icon.FromHandle(handle))liveIcon=(Icon)temp.Clone();
                Icon=liveIcon;
                iconKey=key;
                if(old!=null)old.Dispose();
            }finally{DestroyIcon(handle);}
        }
    }
    readonly Dictionary<string,Bitmap> miniatures=new Dictionary<string,Bitmap>();
    void Stamp(Graphics g,Color ring,Color sparks,int x,int y,int radius){
        string key=ring.ToArgb()+"/"+sparks.ToArgb()+"/"+radius;
        Bitmap cached;
        if(!miniatures.TryGetValue(key,out cached)){
            if(miniatures.Count>=48){
                foreach(var tile in miniatures.Values)tile.Dispose();
                miniatures.Clear();
            }
            cached=new Bitmap(radius*2,radius*2,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using(var canvas=Graphics.FromImage(cached))Enso(canvas,ring,sparks,radius,radius,radius);
            miniatures.Add(key,cached);
        }
        g.DrawImageUnscaled(cached,x-radius,y-radius);
    }
    DateTime nextZoneCheck;
    async void WatchZones(){
        int version=revision;busy=true;
        nextZoneCheck=DateTime.UtcNow.AddSeconds(12);
        try{await SendBatch(null,true);}
        catch(Exception){zoneKey=appliedBlood=verifiedBlood=null;active=-1;nextTry=DateTime.Now.AddSeconds(2);}
        finally{
            busy=false;
            if(!IsDisposed&&(revision!=version||appliedBlood==null)){
                active=-1;Sync();
            }
        }
    }
    void Poll(){
        if(gamePid!=0 && active==selected){
            try{
                using(var p=Process.GetProcessById(gamePid)){
                    if(!p.HasExited){
                        int pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);
                        if(checkOnReturn&&!busy&&pid==gamePid){Sync(true);return;}
                        if(!busy&&options.Blood!=null&&pid==gamePid&&DateTime.UtcNow>=nextZoneCheck){WatchZones();return;}
                        Notify();return;
                    }
                }
            }catch(ArgumentException){}
        }
        Sync();
    }


    readonly System.Windows.Forms.Timer monitor=new System.Windows.Forms.Timer{Interval=1200};
    readonly Bitmap landscape=new Bitmap(408,662,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
    int selected=5,active=-1,hover=-1,gamePid,startedPid,attempts;
    bool busy,alerts=true;
    string status="Buscando Sekiro…";
    IntPtr gameWindow;
    DateTime nextTry;
    int pendingNotice=-1;string pendingCaption;
    DateTime expires;
    void Save(){
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(Settings));
            File.WriteAllLines(Settings,new[]{(selected==Draft?5:selected).ToString(),alerts.ToString(),languages[language]});
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void Choose(int i){
        if(others){
            string main=Hex(Tone(i,2)),glow=Hex(Tone(i,3));
            int preset=i==Draft?0:i+1;
            if(windShop){options.Wind=main;options.WindGlow=glow;options.WindPreset=preset;}
            else{options.Blood=main;options.BloodGlow=glow;options.BloodPreset=preset;}
            drafts[windShop?1:0]=null;
            options.ExtrasUsed=true;edit=i;OpenItem(i);PickSlot(slot);Commit();return;
        }
        if(normalMode){ChooseNormal(i);return;} if(options.OriginalPerfect){options.OriginalPerfect=false;StoreOptions();} if(i==Draft){options.PerfectDraft=new[]{Items[i][2],Items[i][3]};StoreOptions();} perfectIndex=i;selected=i;edit=i;SetLogo(i);revision++;OpenItem(i);PickSlot(slot);active=-1;pendingNotice=-1;toast.Hide();attempts=0;
        nextTry=DateTime.MinValue;Save();Replay();Invalidate();Sync();
    }
    void Status(string s){if(status!=s){status=s;Invalidate();}}
    static bool OtherGame(){
        foreach(string name in new[]{"eldenring","nightreign","darksoulsiii","armoredcore6","start_protected_game"}){
            var running=Process.GetProcessesByName(name);
            foreach(var p in running)p.Dispose();
            if(running.Length>0)return true;
        }
        return false;
    }
    void Notify(){
        if(!alerts||pendingNotice<0||DateTime.Now>expires)return;
        int pid; GetWindowThreadProcessId(GetForegroundWindow(),out pid);
        if(pid==gamePid && gamePid!=0){toast.Flash(pendingNotice,gameWindow,pendingCaption);pendingNotice=-1;}
    }
    bool checkOnReturn;
    async void Sync(bool verifyOnly=false){
        if(busy||IsDisposed)return;
        busy=true;int version=revision;
        try{
            var games=Process.GetProcessesByName("sekiro");
            if(games.Length!=1){
                foreach(var p in games)p.Dispose();
                gamePid=0;monitor.Interval=3500;active=-1;pendingNotice=-1;
                Status(games.Length==0?Tr("Esperando a Sekiro   ·   Vista previa disponible"):Tr("Abre solo una instancia de Sekiro."));return;
            }
            using(var game=games[0]){
                if(gamePid!=game.Id){
                    zoneKey=appliedBlood=verifiedBlood=null;gamePid=game.Id;monitor.Interval=1000;active=-1;attempts=0;nextTry=DateTime.MinValue;pendingNotice=-1;
                }
                gameWindow=game.MainWindowHandle;
                if(gameWindow==IntPtr.Zero || (DateTime.Now-game.StartTime).TotalSeconds<15){
                    Status(Tr("Esperando a que Sekiro termine de iniciar…"));return;
                }
                Notify();
                if((active==selected&&!verifyOnly)||DateTime.Now<nextTry)return;
                                int wanted=selected;
                bool forNormal=normalMode;
                int noticeIndex=others||forNormal?edit:wanted;
                string caption=others?((windShop?Tr("Viento"):Tr("Sangre"))+" · "+(BaseTone==null?Tr("Original"):Title(edit))):options.OriginalPerfect&&!HasNormal?Tr("Original · Ambos parrys"):forNormal?"Normal "+Tr(Sizes[sizeIndex])+" · "+(PairFor(sizeIndex)==null?Tr("Original"):Title(edit)):options.OriginalPerfect?Tr("Perfecto · Original"):Title(wanted);
                if(!verifyOnly)Status(Tr("Aplicando   ·   ")+caption);
                {
                    bool unavailable=false;
                    try{await Reload(wanted,verifyOnly);}catch(WebSocketException){unavailable=true;}
                    if(!unavailable){
                    if(IsDisposed||game.HasExited||wanted!=selected||version!=revision)return;
                    if(verifyOnly){checkOnReturn=false;restoreNormal=false;Notify();return;}
                    checkOnReturn=true;active=wanted;attempts=0;
                    Status(Tr("Confirmado   ·   ")+caption);
                    pendingNotice=noticeIndex;pendingCaption=caption;expires=DateTime.Now.AddSeconds(12);Notify();
                    return;
                    }
                    if(IsDisposed||game.HasExited||version!=revision)return;
                    if(verifyOnly){appliedBlood=verifiedBlood=null;active=-1;pendingNotice=-1;return;}
                    if(startedPid!=gamePid){
                        if(OtherGame()){Status(Tr("Cierra los demás juegos de FromSoftware para activar FXR."));return;}
                        var dir=Path.Combine(Path.GetDirectoryName(Settings),"FXR");
                        var tool=Path.Combine(dir,"reloader-injector.exe");
                        if(!ReadyFXR(dir)){
                            Status(Tr("Descargando FXR desde GitHub…"));
                            try{await SetupFXR(dir);}
                            catch(System.Net.Http.HttpRequestException){throw new IOException(Tr("Comprueba tu conexión a GitHub."));}
                        }
                        if(IsDisposed||game.HasExited||game.Id!=gamePid||OtherGame()||!ReadyFXR(dir))return;
                        using(Process.Start(new ProcessStartInfo(tool){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true})){}
                        startedPid=gamePid;
                    }
                    attempts++;
                    Status(attempts<6?Tr("Conectando con FXR   ·   Vuelve al juego"):Tr("Esperando a FXR   ·   Comprueba que la partida esté cargada"));
                    nextTry=DateTime.Now.AddSeconds(attempts<6?1:4);
                }
            }
        }catch(Exception e){
            if(!IsDisposed&&version==revision){
                appliedBlood=verifiedBlood=null;active=-1;pendingNotice=-1;
                Status(Tr("Reintentando   ·   ")+(e is OperationCanceledException?Tr("Sekiro está ocupado"):e.Message.Split('\n')[0]));
                nextTry=DateTime.Now.AddSeconds(verifyOnly?0:4);
            }
         }finally{
            busy=false;
            if(!IsDisposed&&IsHandleCreated&&(revision!=version||verifyOnly&&active<0)){
                nextTry=DateTime.MinValue;
                BeginInvoke(new Action(()=>Sync()));
            }
        }
    }
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rectangle r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point p);
    static bool Down(int key){return GetAsyncKeyState(key)<0;}
    readonly System.Windows.Forms.Timer panelTimer=new System.Windows.Forms.Timer{Interval=40};
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int WindowStyleOf(IntPtr window,int index);
    bool panelOpen,registered,held,wasMinimized,fullScreenMenu;
    int nextFocus,nextRecovery;
    bool departed,escapeHeld;

    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr win,StringBuilder name,int limit);
    static bool IsDesktop(IntPtr win){
        if(win==IntPtr.Zero||win==GetShellWindow())return true;
        var name=new StringBuilder(80);
        GetClassName(win,name,name.Capacity);
        string c=name.ToString();
        return c=="Progman"||c=="WorkerW"||c=="Shell_TrayWnd";
    }
    void RestoreGame(){
        if(!InGame(returnWindow))return;
        if(IsIconic(returnWindow))ShowWindowAsync(returnWindow,9);
        SetForegroundWindow(returnWindow);
    }
    readonly Stopwatch lastToggle=Stopwatch.StartNew();
    static bool ExclusiveSetting(){
        try{
            string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Sekiro","GraphicsConfig.xml");
            using(var reader=new StreamReader(file,System.Text.Encoding.Unicode,true)){
                for(int i=0;i<12;i++){
                    string line=reader.ReadLine();if(line==null)break;
                    if(line.IndexOf("<ScreenMode>",StringComparison.OrdinalIgnoreCase)>=0)
                        return line.IndexOf(">FULLSCREEN<",StringComparison.OrdinalIgnoreCase)>=0;
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return false;
    }
    void TriggerF2(){
        if(lastToggle.ElapsedMilliseconds<180)return;
        lastToggle.Restart();TogglePanel();
    }
    void FitAfterSwitch(){
        var bounds=Screen.FromHandle(returnWindow).Bounds;
        if(curtain.Bounds!=bounds)curtain.Bounds=bounds;
        if(!Screen.AllScreens.Any(s=>s.Bounds.Contains(new Rectangle(Location,new Size(100,28)))))
            Location=new Point(bounds.X+Math.Max(0,(bounds.Width-Width)/2),bounds.Y+Math.Max(0,(bounds.Height-Height)/2));
    }
    IntPtr returnWindow;
    Point previousPosition;
    Point? menuPosition;
    readonly Stopwatch opening=new Stopwatch();
    class Backdrop:Form{
        public Bitmap Preview;
        public Point PreviewOrigin;
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(Preview!=null)e.Graphics.DrawImageUnscaled(Preview,PreviewOrigin);
        }
        public void ClearPreview(){
            if(Preview==null)return;
            var area=new Rectangle(PreviewOrigin,Preview.Size);
            Preview.Dispose();Preview=null;Invalidate(area);
        }
        protected override void Dispose(bool disposing){
            if(disposing&&Preview!=null){Preview.Dispose();Preview=null;}
            base.Dispose(disposing);
        }
        public Backdrop(){
            ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;BackColor=Color.FromArgb(22,20,19);
            BackgroundImageLayout=ImageLayout.Stretch;DoubleBuffered=true;
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=(IntPtr)4;return;}
            base.WndProc(ref m);
        }
    }
    Backdrop curtain;
    bool InGame(IntPtr w){
        if(w==IntPtr.Zero||gamePid==0)return false;
        int pid;GetWindowThreadProcessId(w,out pid);
        return pid==gamePid;
    }
    void HidePanel(bool back=true){
        if(!panelOpen)return;
        panelOpen=false;padOwner=-1;padVisible=padMoving=padAdjust=false;padHex=-1;padHeld=0;panelTimer.Interval=40;
        if(WindowState==FormWindowState.Normal)menuPosition=Location;
        Capture=false;dragging=false;adjusting=-1;
        if(back&&fullScreenMenu)RestoreGame();
        TopMost=false;
        if(curtain!=null){
            var img=curtain.BackgroundImage;curtain.BackgroundImage=null;
            curtain.Dispose();curtain=null;if(img!=null)img.Dispose();
        }
        if(wasMinimized)WindowState=FormWindowState.Minimized;
        if(WindowState==FormWindowState.Normal)Location=previousPosition;
        if(back&&InGame(returnWindow)){
            if(IsIconic(returnWindow))ShowWindowAsync(returnWindow,9);
            SetForegroundWindow(returnWindow);
        }

        Invalidate();
    }
    void FreePanel(){
        if(registered){UnregisterHotKey(Handle,221);registered=false;}
        HidePanel();
    }
    [DllImport("user32.dll")] static extern IntPtr SetActiveWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr window);
    bool ReadyForPad(){
        return panelOpen&&!departed&&Visible&&Enabled&&WindowState!=FormWindowState.Minimized&&padDialog==null;
    }
    void FocusMenu(){
        if(!panelOpen||departed||!Enabled||padDialog!=null)return;
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        TopMost=true;BringToFront();SetForegroundWindow(Handle);Activate();SetActiveWindow(Handle);if(!ContainsFocus)SetFocus(Handle);
    }
    void TogglePanel(){
        if(panelOpen){HidePanel();return;}
        var win=GetForegroundWindow();
        if(!InGame(win))return;
        Rectangle r;Point origin=Point.Empty;
        if(!GetClientRect(win,out r)||!ClientToScreen(win,ref origin)||r.Width<64||r.Height<64)return;
        var screen=Screen.FromHandle(win).Bounds;
        r.Location=origin;r=Rectangle.Intersect(r,screen);
        if(r.Width<64||r.Height<64)return;
        fullScreenMenu=ExclusiveSetting()||(WindowStyleOf(win,-16)&0x00C00000)==0||r==screen;if(fullScreenMenu)r=screen;
        var scene=new Bitmap(r.Width,r.Height);
        try{
            using(var g=Graphics.FromImage(scene)){
                g.CopyFromScreen(r.Location,Point.Empty,r.Size);
                using(var brush=new SolidBrush(Color.FromArgb(95,0,0,0)))g.FillRectangle(brush,0,0,r.Width,r.Height);
            }
        }catch(System.ComponentModel.Win32Exception){scene.Dispose();scene=null;}
        wasMinimized=WindowState==FormWindowState.Minimized;
        previousPosition=wasMinimized?RestoreBounds.Location:Location;
        returnWindow=win;panelOpen=true;panelTimer.Interval=16;padArmed=true;nextRecovery=100;departed=false;escapeHeld=Down(27);
        curtain=new Backdrop{Bounds=r,BackgroundImage=scene,TopMost=true};
        if(fullScreenMenu){
            nextFocus=120;nextRecovery=100;

        }
        if(!fullScreenMenu)curtain.Show();
        if(wasMinimized&&!fullScreenMenu)WindowState=FormWindowState.Normal;
        var savedSize=wasMinimized&&fullScreenMenu?RestoreBounds.Size:Size;
        var pos=menuPosition??new Point(r.Left+(r.Width-savedSize.Width)/2,r.Top+(r.Height-savedSize.Height)/2);
        if(!menuPosition.HasValue||!Screen.AllScreens.Any(s=>s.Bounds.Contains(new Rectangle(pos,new Size(120,30)))))
            pos=new Point(Math.Max(screen.Left,Math.Min(screen.Right-savedSize.Width,r.Left+(r.Width-savedSize.Width)/2)),Math.Max(screen.Top,Math.Min(screen.Bottom-savedSize.Height,r.Top+(r.Height-savedSize.Height)/2)));
        if(fullScreenMenu){
            if(!wasMinimized){
                curtain.Preview=new Bitmap(Width,Height);
                try{DrawToBitmap(curtain.Preview,new Rectangle(Point.Empty,Size));}
                catch(ArgumentException){curtain.ClearPreview();}
                curtain.PreviewOrigin=new Point(pos.X-r.Left,pos.Y-r.Top);
            }
            else{
                curtain.Preview=new Bitmap(1016,662);
                using(var canvas=Graphics.FromImage(curtain.Preview)){
                    canvas.Clear(BackColor);
                    OnPaint(new PaintEventArgs(canvas,new Rectangle(0,0,1016,662)));
                }
                curtain.PreviewOrigin=new Point(pos.X-r.Left+(savedSize.Width-1016)/2,pos.Y-r.Top+savedSize.Height-662-(savedSize.Width-1016)/2);
            }
            curtain.Show();curtain.Refresh();
            if(wasMinimized)WindowState=FormWindowState.Normal;
        }
        Location=pos;
        opening.Restart();ActiveControl=null;StartPad();
        FocusMenu();
        BeginInvoke(new Action(()=>{
            if(!panelOpen||departed||padDialog!=null||!Enabled||Down(18)||Down(91)||Down(92))return;
            if(GetForegroundWindow()!=Handle||!ContainsFocus)FocusMenu();
        }));
        Invalidate();if(fullScreenMenu){Update();curtain.ClearPreview();}Replay();
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0xff)ReadSony(m.LParam);if(m.Msg==0xfe&&m.WParam.ToInt32()==2&&m.LParam==sonyDevice){sonyDevice=IntPtr.Zero;sonyTime=-5000;}
        if(m.Msg==0x312&&m.WParam.ToInt32()==221){if(!held)TriggerF2();held=true;return;}
        if(panelOpen&&m.Msg==0x112&&((m.WParam.ToInt64()&0xfff0)==0xf020)){HidePanel();return;}
        base.WndProc(ref m);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
        if(panelOpen&&keyData==Keys.Escape){
            if(packs.DroppedDown||languagePicker.DroppedDown)return base.ProcessCmdKey(ref msg,keyData);
            escapeHeld=true;HidePanel();return true;
        }
        return base.ProcessCmdKey(ref msg,keyData);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PadState {
        public uint packet;
        public ushort buttons;
        public byte lt,rt;
        public short x,y,rx,ry;
    }
    [DllImport("xinput1_4.dll",EntryPoint="XInputGetState")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint ReadController(uint index,out PadState state);
    readonly int[] lastButtons=new int[5];
    readonly long[] probeAt=new long[5];
    readonly Stopwatch padClock=Stopwatch.StartNew();
    int padOwner=-1,padRow,padColumn,padHeld,padHex=-1;
    bool padVisible,padArmed,padMoving,padAdjust,padDisabled;
    long padNext,padTime;
    double wheelX,wheelY;
    Form padDialog;
    Action<int,int> padDialogInput;
    string PadText(string en,string es,string fr){return language==1?es:language==2?fr:en;}
    [StructLayout(LayoutKind.Sequential)]
    struct GamepadDevice {public ushort page,usage;public uint flags;public IntPtr window;}
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(GamepadDevice[] list,uint count,uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h,uint cmd,byte[] buf,ref uint size,uint header);
    [DllImport("user32.dll",EntryPoint="GetRawInputDeviceInfoW")] static extern uint PadInfo(IntPtr device,uint cmd,byte[] buf,ref uint size);
    readonly byte[] hidPacket=new byte[2048];
    static readonly byte[] arrows={1,9,8,10,2,6,4,5,0};
    IntPtr sonyDevice;
    PadState sonyState;
    long sonyTime=-5000,chordAt=-1000;
    bool useSony;
    void WatchPads(){
        var device=new GamepadDevice{page=1,usage=5,flags=0x2100,window=Handle};
        RegisterRawInputDevices(new[]{device},1,(uint)Marshal.SizeOf(device));
    }
    static bool DecodeSony(byte[] data,int pos,int size,out PadState p){
        p=new PadState();
        if(size<10||pos<0||pos>data.Length-size)return false;
        int id=data[pos];if(id!=1&&id!=49)return false;
        int start=pos+(id==49?2:1);
        bool shortReport=id==1&&size!=64;
        int offset=start+(shortReport?4:7);
        if(offset+1>=pos+size)return false;
        int face=data[offset],misc=data[offset+1],dir=face&15;
        if(dir>8)return false;
        p.buttons=(ushort)(arrows[dir]|((misc&3)<<8)|(misc&192)|((face&32)<<7)|((face&64)<<7)|((face&16)<<10)|((face&128)<<8));
        p.x=(short)((data[start]-128)*256);p.y=(short)((127-data[start+1])*256);
        p.lt=data[start+(shortReport?7:4)];p.rt=data[start+(shortReport?8:5)];
        return true;
    }
    void ReadSony(IntPtr input){
        uint bytes=(uint)hidPacket.Length;int header=8+2*IntPtr.Size;
        uint n=GetRawInputData(input,0x10000003,hidPacket,ref bytes,(uint)header);
        if(n>bytes||n<header+8||n>hidPacket.Length||BitConverter.ToInt32(hidPacket,0)!=2)return;
        var dev=IntPtr.Size==8?new IntPtr(BitConverter.ToInt64(hidPacket,8)):new IntPtr(BitConverter.ToInt32(hidPacket,8));
        if(dev==IntPtr.Zero)return;
        if(dev!=sonyDevice){
            if(sonyDevice!=IntPtr.Zero&&padClock.ElapsedMilliseconds-sonyTime<800)return;
            var info=new byte[32];info[0]=32;uint len=32;
            if(PadInfo(dev,0x2000000b,info,ref len)!=32||BitConverter.ToUInt32(info,8)!=0x54c)return;
            uint product=BitConverter.ToUInt32(info,12);
            if(product!=0xce6&&product!=0xdf2)return;
            sonyDevice=dev;
        }
        int size=BitConverter.ToInt32(hidPacket,header),count=BitConverter.ToInt32(hidPacket,header+4);
        if(size<10||count<1||count>(n-header-8)/size)return;
        PadState p;
        if(DecodeSony(hidPacket,header+8+(count-1)*size,size,out p)){sonyState=p;sonyTime=padClock.ElapsedMilliseconds;}
    }
    uint Controller(int i,out PadState p){
        if(i==4){p=sonyState;return padClock.ElapsedMilliseconds-sonyTime<800?0u:1167u;}
        p=new PadState();if(padDisabled)return 1167;
        try{return ReadController((uint)i,out p);}
        catch(DllNotFoundException){padDisabled=true;}catch(EntryPointNotFoundException){padDisabled=true;}
        return 1167;
    }
    string PadLabels(string text){
        return useSony?text.Replace("LB / RB","L1 / R1").Replace("LB/RB","L1/R1").Replace("LS ","Stick ").Replace("A ","× ").Replace("B ","○ ").Replace("X ","□ ").Replace("Y ","△ "):text;
    }
    void PollPad(bool active,bool mine){
        if(!active&&!mine&&!panelOpen)return;
        long now=padClock.ElapsedMilliseconds;bool menuInput=ReadyForPad();
        for(int i=4;i>=0;i--){
            if(now<probeAt[i])continue;
            PadState p;
            try{
                if(Controller(i,out p)!=0){
                    probeAt[i]=i==4?0:now+1200;lastButtons[i]=0;
                    if(i==padOwner){padOwner=-1;padMoving=padAdjust=false;padHeld=0;}
                    continue;
                }
            }catch(DllNotFoundException){padDisabled=true;return;}catch(EntryPointNotFoundException){padDisabled=true;return;}
            int b=p.buttons,prev=lastButtons[i],press=b&~prev;lastButtons[i]=b;
            bool chord=(b&136)==136;
            if(chord&&(prev&136)!=136&&(b&64)==0&&padDialog==null&&(active||panelOpen&&!departed)){
                if(panelOpen&&padOwner>=0&&padOwner!=i)continue;
                if(now-chordAt<340)continue;chordAt=now;useSony=i==4;padOwner=i;padArmed=false;padHeld=0;
                TogglePanel();
                if(panelOpen){padArmed=false;padVisible=true;StartPad();padTime=now;Invalidate();}
                return;
            }
            if(padOwner<0&&(press!=0||Math.Abs((int)p.x)>8200||Math.Abs((int)p.y)>8200)&&(menuInput||(mine&&GetForegroundWindow()==Handle))){useSony=i==4;padOwner=i;padArmed=true;}
            if(i!=padOwner||(!mine&&!menuInput)||(panelOpen&&departed)||chord)continue;if((prev&136)==136){padArmed=false;continue;}
            if(!padArmed){if((b&0xfbcf)==0)padArmed=true;continue;}
            if(padDialog==null&&!menuInput&&(GetForegroundWindow()!=Handle||!Enabled))continue;
            if(padDialog!=null&&(!padDialog.Enabled||GetForegroundWindow()!=padDialog.Handle))continue;
            int dir=b&15,move=0;
            if(dir==0)padHeld=0;
            else if(dir!=padHeld||now>=padNext){move=dir;padNext=now+(padHeld==dir?105:340);padHeld=dir;}
            double dt=Math.Max(.004,Math.Min(.045,(now-padTime)/1000.0));padTime=now;
            if(padDialog!=null){padDialogInput(press,move);continue;}
            if(move!=0||(press&0xf300)!=0||padMoving||Math.Abs((int)p.x)>8200||Math.Abs((int)p.y)>8200)
                ControlPad(p,press,move,dt);
        }
    }
    List<Rectangle[]> PadRows(){
        var rows=new List<Rectangle[]>();
        rows.Add(Enumerable.Range(0,4).Select(ModeBox).ToArray());
        if(normalMode||others)rows.Add(new[]{resetBox,linkBox});
        if(advanced){
            rows.Add(new[]{new Rectangle(436,66,273,36),new Rectangle(715,66,273,36)});
            for(int i=0;i<5;i++)rows.Add(new[]{Rail(i)});
            rows.Add(new[]{defaultBox,returnBox});
        }else{
            if(normalMode)rows.Add(Enumerable.Range(0,5).Select(SizeBox).ToArray());
            if(others)rows.Add(new[]{SourceBox(0),SourceBox(1)});
            var tabs=Enumerable.Range(0,4).Select(i=>new Rectangle(431+i*119,65,117,39)).ToList();
            int count=VisibleItems().Length;
            if(count>8){tabs.Add(previous);tabs.Add(next);}
            rows.Add(tabs.ToArray());
            for(int k=0;k<8&&k+page*8<count;k+=4)
                rows.Add(Enumerable.Range(k,Math.Min(4,count-page*8-k)).Select(Cell).ToArray());
            if(tab==3&&packs.Items.Count>0)rows.Add(new[]{packs.Bounds});
            rows.Add(new[]{ringBox,sparkBox});
            rows.Add(new[]{slider});
            rows.Add(new[]{apply,store});
            rows.Add(new[]{originalBox,toggle});
        }
        rows.Add(new[]{languagePicker.Bounds});
        return rows;
    }
    Rectangle PadTarget(List<Rectangle[]> rows){
        padRow=Math.Max(0,Math.Min(rows.Count-1,padRow));
        padColumn=Math.Max(0,Math.Min(rows[padRow].Length-1,padColumn));
        return rows[padRow][padColumn];
    }
    Rectangle leftMemory,rightMemory,sectionAnchor;
    static bool LeftPane(Rectangle rect){return rect.Left<408;}
    static int MiddleY(Rectangle rect){return rect.Top+rect.Height/2;}
    void LocatePad(List<Rectangle[]> rows,Rectangle wanted){
        int score=int.MaxValue;
        for(int i=0;i<rows.Count;i++){
            if(LeftPane(rows[i][0])!=LeftPane(wanted))continue;
            for(int j=0;j<rows[i].Length;j++){
                var cell=rows[i][j];
                int d=cell==wanted?-1:Math.Abs(MiddleY(cell)-MiddleY(wanted))*10+Math.Abs(cell.X+cell.Width/2-wanted.X-wanted.Width/2);
                if(d<score){score=d;padRow=i;padColumn=j;}
            }
        }
    }
    void MovePad(List<Rectangle[]> rows,Rectangle target,int dx,int dy){
        bool left=LeftPane(target);
        if(dy!=0){
            int best=int.MaxValue,chosen=padRow;
            for(int i=0;i<rows.Count;i++){
                if(LeftPane(rows[i][0])!=left)continue;
                int distance=(MiddleY(rows[i][0])-MiddleY(rows[padRow][0]))*dy;
                if(distance>0&&distance<best){best=distance;chosen=i;}
            }
            padRow=chosen;PadTarget(rows);return;
        }
        int col=padColumn+dx;
        if(col>=0&&col<rows[padRow].Length){padColumn=col;return;}
        if((left&&dx<0)||(!left&&dx>0))return;
        if(left)leftMemory=target;else rightMemory=target;
        var saved=left?rightMemory:leftMemory;
        if(saved.IsEmpty)saved=left?Cell(0):ModeBox(3);
        LocatePad(rows,saved);
        padColumn=left?0:rows[padRow].Length-1;
    }
    void StartPad(){
        leftMemory=rightMemory=sectionAnchor=Rectangle.Empty;
        padAdjust=false;padHeld=0;padColumn=0;
        LocatePad(PadRows(),advanced?Rail(0):Cell(0));
    }
    void DrawPad(Graphics g){
        if(!padVisible)return;
        var target=PadTarget(PadRows());
        using(var line=new Pen(padAdjust||padHex>=0?Ivory:Gold,2))
            g.DrawRectangle(line,Rectangle.Inflate(target,3,3));
        if(padHex>=0){
            var box=codes[slot-2];int x=box.Left+box.GetPositionFromCharIndex(padHex+1).X;
            using(var line=new Pen(Gold,2))g.DrawLine(line,x,box.Bottom+2,x+8,box.Bottom+2);
        }
        PadHint(g);
    }
    void PadHint(Graphics g){
        if(!padVisible)return;
        using(var brush=new SolidBrush(Color.FromArgb(26,22,19)))g.FillRectangle(brush,8,351,392,58);
        string top=PadText("A  Select     B  Back     LB / RB  Sections","A  Elegir     B  Volver     LB / RB  Secciones","A  Choisir     B  Retour     LB / RB  Sections");
        string bottom=PadText("LS  Color     X  Layer     Y  Apply     R3  HEX","LS  Color     X  Capa     Y  Aplicar     R3  HEX","LS  Couleur     X  Couche     Y  Appliquer     R3  HEX");
        if(advanced||padAdjust)bottom=PadText("Left / Right  Adjust     A  Confirm","Izq. / Der.  Ajustar     A  Confirmar","Gauche / Droite  Régler     A  Confirmer");
        if(padHex>=0)bottom=PadText("Left / Right  Digit     Up / Down  Value","Izq. / Der.  Dígito     Arriba / Abajo  Valor","Gauche / Droite  Chiffre     Haut / Bas  Valeur");
        Center(g,PadLabels(top),new Rectangle(8,352,392,27),Ivory);Center(g,PadLabels(bottom),new Rectangle(8,378,392,27),Gold);
    }
    void ControlPad(PadState p,int press,int move,double dt){
        if(!padVisible){padVisible=true;hover=-1;Invalidate();}
        if(panelOpen&&GetForegroundWindow()!=Handle&&opening.ElapsedMilliseconds>=nextRecovery){nextRecovery=(int)opening.ElapsedMilliseconds+500;FocusMenu();}
        var rows=PadRows();var target=PadTarget(rows);
        int dx=(move&8)!=0?1:(move&4)!=0?-1:0,dy=(move&2)!=0?1:(move&1)!=0?-1:0;
        bool a=(press&4096)!=0,b=(press&8192)!=0;
        if(padHex>=0){
            if(a||b||(press&128)!=0){padHex=-1;ActiveControl=null;Replay();}
            else{
                padHex=Math.Max(0,Math.Min(5,padHex+dx));
                if(dy!=0){
                    var box=codes[slot-2];var chars=Hex(Tone(edit,slot)).ToCharArray();
                    const string digits="0123456789ABCDEF";
                    chars[padHex+1]=digits[(digits.IndexOf(chars[padHex+1])-dy+16)%16];
                    box.Text=new string(chars);
                }
            }
            Invalidate();return;
        }
        if(move!=0||(press!=0&&(press&768)==0))sectionAnchor=Rectangle.Empty;
        if(b&&padAdjust){padAdjust=false;Invalidate();return;}if(b){if(panelOpen)HidePanel();else{padVisible=false;Invalidate();}return;}
        if((press&768)!=0){
            int mode=advanced?3:others?2:normalMode?1:0;
            if(sectionAnchor.IsEmpty)sectionAnchor=target;int nextMode=(mode+((press&512)!=0?1:3))%4;padMoving=padAdjust=false;
            MenuClick(new[]{130,131,144,134}[nextMode],Point.Empty);LocatePad(PadRows(),sectionAnchor);Invalidate();return;
        }
        if(!advanced){
            if((press&16384)!=0){PickSlot(5-slot);padMoving=padAdjust=false;padRow=rows.FindIndex(row=>row[0]==ringBox);padColumn=slot-2;Invalidate();return;}
            if((press&32768)!=0){Pick(new Point(apply.X+8,apply.Y+8));return;}
            if((press&128)!=0){padAdjust=false;padHex=0;padRow=rows.FindIndex(row=>row[0]==ringBox);padColumn=slot-2;UpdateCodes();Invalidate();return;}
        }
        if(dy!=0){padAdjust=false;MovePad(rows,target,0,dy);Invalidate();return;}
        int rail=advanced?Array.FindIndex(Enumerable.Range(0,5).Select(Rail).ToArray(),r=>r==target):-1;
        if(dx!=0||a){
            bool adjustable=rail>=0||target==slider||target==languagePicker.Bounds||target==packs.Bounds;
            if(adjustable&&a){
                if(padAdjust&&target==slider)Pick(new Point(apply.X+8,apply.Y+8));
                padAdjust=!padAdjust;Invalidate();return;
            }
            if(dx!=0&&!padAdjust){MovePad(rows,target,dx,0);Invalidate();return;}
            if(target==languagePicker.Bounds||target==packs.Bounds){
                var box=target==packs.Bounds?packs:languagePicker;
                if(box.Items.Count>0)box.SelectedIndex=Math.Max(0,Math.Min(box.Items.Count-1,box.SelectedIndex+dx));
            }else if(rail>=0){
                if(dx!=0){ControlsForMode[rail]=Math.Max(0,Math.Min(200,ControlsForMode[rail]+dx*(p.lt>80?1:5)));padAdjust=true;}
                if(a||dx!=0){if(normalMode)restoreNormal=true;Commit();}
            }else if(target==slider){
                if(dx!=0){sliding=true;Change(new Point(slider.X+(int)Math.Round(value*slider.Width)+dx*(p.lt>80?1:6),slider.Y));sliding=false;}
                if(a)Pick(new Point(apply.X+8,apply.Y+8));
            }else if(dx!=0)MovePad(rows,target,dx,0);
            else if(target==store)BeginInvoke(new Action(()=>Pick(new Point(store.X+12,store.Y+12))));else Pick(new Point(target.X+target.Width/2,target.Y+target.Height/2));
            padMoving=false;Invalidate();return;
        }
        if(advanced)return;
        double x=p.x,y=-p.y,len=Math.Sqrt(x*x+y*y);
        if(len<=8200){if(padMoving){padMoving=false;Replay();}return;}
        if(!padMoving){wheelX=120*sat*Math.Cos(hue);wheelY=120*sat*Math.Sin(hue);padMoving=true;}
        double speed=Math.Min(1,(len-8200)/24567);
        double step=dt*(p.lt>80?44:212)*speed*speed;
        wheelX+=step*x/len;wheelY+=step*y/len;
        double radius=Math.Sqrt(wheelX*wheelX+wheelY*wheelY);
        if(radius>120){wheelX*=120/radius;wheelY*=120/radius;}
        sliding=false;Change(new Point(554+(int)Math.Round(wheelX),479+(int)Math.Round(wheelY)));
    }
    void MenuInstructions(Graphics g){
        string label=panelOpen?"F2 / Esc   ·   "+Tr("Cerrar"):Tr("F2   Abrir menú");
        string chord=PadText("D-pad Right + R3","Cruceta derecha + R3","Flèche droite + R3");
        Center(g,label,new Rectangle(418,614,172,23),Gold);
        Center(g,chord,new Rectangle(418,636,172,23),Ivory);
        if(normalMode||others)Center(g,status,new Rectangle(593,615,250,40),Ash);
    }
    void PadSave(Form dialog,ComboBox group,TextBox name,Button save){
        int field=0,pos=0;
        var hint=new Label{Left=12,Top=206,Width=320,Height=47,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Gold};
        hint.Text=PadText("A Next    B Back    Y Save    X Erase","A Siguiente    B Volver    Y Guardar    X Borrar","A Suivant    B Retour    Y Sauver    X Effacer")+"\n"+
            PadText("↑↓ Letter    ←→ Position    LB/RB Pack","↑↓ Letra    ←→ Posición    LB/RB Pack","↑↓ Lettre    ←→ Position    LB/RB Pack");
        hint.Text=PadLabels(hint.Text);dialog.ClientSize=new Size(342,264);dialog.Controls.Add(hint);
        Action focus=()=>{
            if(field==2){save.Focus();return;}
            if(field==0){group.Focus();group.Select(pos,pos<group.Text.Length?1:0);}
            else{name.Focus();name.Select(pos,pos<name.Text.Length?1:0);}
        };
        dialog.Shown+=delegate{focus();};
        padDialog=dialog;
        padDialogInput=(press,move)=>{
            if((press&8192)!=0){dialog.Close();return;}
            if((press&32768)!=0||((press&4096)!=0&&(field==2||save.Focused))){save.PerformClick();return;}
            if((press&768)!=0&&group.Items.Count>0){
                group.SelectedIndex=(Math.Max(0,group.SelectedIndex)+group.Items.Count+((press&512)!=0?1:-1))%group.Items.Count;
                field=0;pos=0;focus();return;
            }
            if((press&4096)!=0){field++;pos=0;focus();return;}
            if(field==2){if(move!=0){field=0;pos=0;focus();}return;}
            if(move==0&&(press&16384)==0)return;
            string s=field==0?group.Text:name.Text;
            pos=Math.Min(pos,s.Length);
            if((press&16384)!=0&&s.Length>0){pos=Math.Min(pos,s.Length-1);s=s.Remove(pos,1);}
            if(move==4||move==8)pos=Math.Min(s.Length,Math.Max(0,pos+(move==4?-1:1)));
            if((move==1||move==2)&&pos<(field==0?24:18)){
                const string chars=" ABCDEFGHIJKLMNÑOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_.";
                int i=pos==s.Length?0:Math.Max(0,chars.IndexOf(s[pos]));
                if(pos<s.Length)s=s.Remove(pos,1);
                s=s.Insert(pos,chars[(i+chars.Length+(move==1?1:-1))%chars.Length].ToString());
            }
            if(field==0)group.Text=s;else name.Text=s;
            focus();
        };
        try{dialog.ShowDialog(this);}finally{padDialog=null;padDialogInput=null;padArmed=false;}
    }
    void PanelTick(){
        var win=GetForegroundWindow();
        bool active=InGame(win);
        int pid;GetWindowThreadProcessId(win,out pid);
        bool mine=pid==ownPid;
        if(panelOpen){
            if((Down(18)&&Down(9))||Down(91)||Down(92))departed=true;else if(mine||active)departed=false;

        }
        bool before=panelOpen;
        PollPad(active,mine);if(before!=panelOpen||win!=GetForegroundWindow())return;
        if(panelOpen){
            if(!InGame(returnWindow)){HidePanel(false);return;}
            var elapsed=opening.ElapsedMilliseconds;



            bool esc=Down(27);
            if(esc&&!escapeHeld&&!departed&&(win==Handle||active||IsDesktop(win))){
                escapeHeld=true;HidePanel();return;
            }
            escapeHeld=esc;
            if(fullScreenMenu&&elapsed>=nextFocus&&elapsed<4000){
                nextFocus=(int)elapsed+250;
                FitAfterSwitch();
            }
            if(!departed&&Enabled&&padDialog==null&&elapsed>=nextRecovery&&
              (active||win==curtain.Handle||IsDesktop(win)||(!mine&&elapsed<3000))){
                nextRecovery=(int)elapsed+500;
                if(!curtain.Visible)curtain.Show();
                if(IsIconic(curtain.Handle))curtain.WindowState=FormWindowState.Normal;
                FocusMenu();
            }
        }
        bool need=active||(panelOpen&&(win==Handle||(!mine&&!departed)));
        if(need&&!registered)registered=RegisterHotKey(Handle,221,0x4000,0x71);
        if(!need&&registered){UnregisterHotKey(Handle,221);registered=false;}
        bool key=Down(0x71);
        if(need&&key&&!held)TriggerF2();
        held=key;
    }
    readonly int ownPid=Process.GetCurrentProcess().Id;
    void PaintScenery(){
        using(var g=Graphics.FromImage(landscape)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var sky=new LinearGradientBrush(new Point(0,0),new Point(0,662),Color.FromArgb(31,35,39),Color.FromArgb(149,123,95)))g.FillRectangle(sky,0,0,408,662);
            var rng=new Random(71);
            Dot(g,Color.FromArgb(183,64,43),285,130,72);
            for(int layer=0;layer<4;layer++){
                var ridge=new List<PointF>();
                float drift=0;
                for(int x=-5;x<420;x+=3){
                    drift=.9f*drift+rng.Next(-5,6);
                    float y=205+layer*70+(float)(35*Math.Sin(.015*x+layer*2)+18*Math.Sin(.031*x+layer))+drift;
                    ridge.Add(new PointF(x,y));
                    if(layer>=2 && rng.Next(4)==0){
                        float h=rng.Next(12,46);
                        ridge.Add(new PointF(x+4,y-h));ridge.Add(new PointF(x+8,y+4));
                    }
                }
                ridge.Add(new PointF(420,662));ridge.Add(new PointF(-5,662));
                using(var brush=new SolidBrush(Color.FromArgb(63-layer*15,64-layer*15,63-layer*15)))g.FillPolygon(brush,ridge.ToArray());
                for(int j=0;j<20;j++){
                    int x=rng.Next(-210,380),y=rng.Next(140,310)+layer*39;
                    Stroke(g,Color.FromArgb(17,Ivory),rng.Next(1,4),x,y,x+rng.Next(50,280),y-3);
                }
            }
            Color black=Color.FromArgb(18,19,19);
            for(int i=0;i<2;i++){
                int x=54+i*102;
                Stroke(g,black,10,x,268,x+(i==0?-9:9),464);
            }
            Stroke(g,black,7,28,297,181,297);
            for(int i=0;i<10;i++)using(var pen=new Pen(black,2))g.DrawBezier(pen,12,255+i,72,270+i,133,270+i,197,255+i);
            Stroke(g,black,9,105,269,105,297);
            using(var shade=new LinearGradientBrush(new Point(0,310),new Point(0,662),Color.Transparent,Color.FromArgb(12,14,16)))g.FillRectangle(shade,0,310,408,352);
            for(int i=0;i<19000;i++){
                int x=rng.Next(408),y=rng.Next(662);
                Stroke(g,Color.FromArgb(rng.Next(6,29),i%2==0?Ivory:black),1,x,y,x+1,y);
            }
        }
    }
    int edit,tab,page,slot=2,revision;
    bool dragging,sliding;
    readonly ComboBox packs=new ComboBox();
    readonly Bitmap wheel=new Bitmap(242,242);
    readonly Rectangle toggle=new Rectangle(849,616,158,43);
    readonly Rectangle slider=new Rectangle(700,488,284,15);
    readonly Rectangle apply=new Rectangle(699,535,112,40),store=new Rectangle(821,535,165,40);
    readonly Rectangle ringBox=new Rectangle(699,410,137,53),sparkBox=new Rectangle(847,410,139,53);
    readonly Rectangle previous=new Rectangle(920,71,34,32),next=new Rectangle(958,71,34,32);
    static Color Hue(double angle,double saturation,double value){
        double h=(angle*3/Math.PI+6)%6;
        Func<int,int> channel=n=>{
            double k=(n+h)%6;
            return (int)Math.Round(255*value*(1-saturation*Math.Max(0,Math.Min(1,Math.Min(k,4-k)))));
        };
        return Color.FromArgb(channel(5),channel(3),channel(1));
    }
    static double Brightness(Color c){return Math.Max(c.R,Math.Max(c.G,c.B))/255.0;}
    void MakeWheel(){
        for(int x=0;x<242;x++)for(int y=0;y<242;y++){
            double dx=x-121,dy=y-121,s=Math.Sqrt(dx*dx+dy*dy)/120;
            if(s<=1)wheel.SetPixel(x,y,Hue(Math.Atan2(dy,dx),s,1));
        }
    }
    double hue,sat,value;
    readonly TextBox[] codes={new TextBox(),new TextBox()};
    bool updatingCodes;
    void UpdateCodes(TextBox keep=null){
        updatingCodes=true;
        for(int j=0;j<2;j++){
            var box=codes[j];
            box.Visible=!advanced;
            if(box==keep)continue;
            box.Text=Hex(Tone(edit,j+2));
            box.ForeColor=Gold;
        }
        updatingCodes=false;
    }
    void InitCode(int part){
        var box=codes[part-2];
        box.SetBounds((part==2?ringBox:sparkBox).X+46,436,84,21);
        box.BorderStyle=BorderStyle.None;
        box.Font=new Font("Consolas",15,GraphicsUnit.Pixel);
        box.BackColor=Color.FromArgb(30,28,25);
        box.CharacterCasing=CharacterCasing.Upper;
        box.TextAlign=HorizontalAlignment.Center;
        box.Enter+=delegate{PickSlot(part);BeginInvoke(new Action(()=>{if(box.Focused)box.SelectAll();}));};
        box.KeyDown+=(s,e)=>{
            if(e.KeyCode==Keys.Escape){UpdateCodes();ActiveControl=null;e.SuppressKeyPress=true;}
            if(e.KeyCode==Keys.Enter){
                e.SuppressKeyPress=true;
                if(box.ForeColor==Gold){UpdateCodes();ActiveControl=null;Replay();}
                else box.SelectAll();
            }
        };
        box.TextChanged+=delegate{
            if(updatingCodes)return;
            string code=box.Text.Trim().ToUpperInvariant();
            if(code.StartsWith("#"))code=code.Substring(1);
            if(code.Length!=6||!code.All(Uri.IsHexDigit)){box.ForeColor=Color.Salmon;return;}
            box.ForeColor=Gold;
            if(edit!=Draft){
                Items[Draft][2]=Items[edit][2];Items[Draft][3]=Items[edit][3];edit=Draft;
            }
            int named=Array.IndexOf(Swatches,code);
            
            Items[Draft][part]=named<0?"#"+code:Names[named];
            PickSlot(part,box);Replay();
        };
        Controls.Add(box);
    }
    void PickSlot(int part,TextBox keep=null){
        UpdateCodes(keep);

        slot=part;
        Color c=Tone(edit,slot);
        value=Brightness(c);
        hue=c.GetHue()*Math.PI/180;
        sat=value==0?0:1-Math.Min(c.R,Math.Min(c.G,c.B))/(255*value);
        Invalidate();
    }
    readonly Stopwatch iconRefresh=Stopwatch.StartNew();
    void Change(Point p){
        if(edit!=Draft){
            Items[Draft][2]=Items[edit][2];Items[Draft][3]=Items[edit][3];edit=Draft;
        }
        if(sliding)value=Math.Min(1,Math.Max(0,(p.X-slider.X)/(double)slider.Width));
        else{
            double dx=p.X-554,dy=p.Y-479;
            hue=Math.Atan2(dy,dx);sat=Math.Min(1,Math.Sqrt(dx*dx+dy*dy)/120);
            if(value<.01)value=1;
        }
        
        Items[Draft][slot]=Hex(Hue(hue,sat,value));UpdateCodes();
        
        Invalidate();
    }
    string Group{get{return tab==3?packs.Text:Groups[tab];}}
    int[] VisibleItems(){
        return Enumerable.Range(0,Draft).Where(i=>Items[i][0]==Group).ToArray();
    }
    void OpenTab(int n){
        tab=n;page=0;packs.Visible=!advanced&&n==3&&packs.Items.Count>0;
        Invalidate();
    }
    void OpenItem(int i){
        if(i==Draft)return;
        OpenTab(i>=Factory?3:Array.IndexOf(Groups,Items[i][0]));
        if(tab==3)packs.SelectedItem=Items[i][0];
        page=Array.IndexOf(VisibleItems(),i)/8;
    }
        static void WritePack(List<string[]> custom){
        Directory.CreateDirectory(Path.GetDirectoryName(Library));
        File.WriteAllText(Library+".tmp",Json.Serialize(custom));
        if(File.Exists(Library))File.Replace(Library+".tmp",Library,null);else File.Move(Library+".tmp",Library);
    }
    void SaveMix(){
        using(var dialog=new Form{Text=Tr("Guardar mezcla"),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(342,220),BackColor=BackColor,ForeColor=Ivory,Font=Font,MaximizeBox=false,MinimizeBox=false}){
            var group=new ComboBox{Left=22,Top=38,Width=297,MaxLength=24};
            group.Items.AddRange(packs.Items.Cast<object>().ToArray());
            group.Text=String.IsNullOrEmpty(packs.Text)?Tr("Mi colección"):packs.Text;
            var name=new TextBox{Left=22,Top=104,Width=297,MaxLength=18,Text=Tr("Mezcla ")+(Draft-Factory+1)};
            var save=new Button{Text=Tr("Guardar"),Left=190,Top=159,Width=130,Height=38,BackColor=Color.Sienna,FlatStyle=FlatStyle.Flat};
            dialog.Controls.AddRange(new Control[]{new Label{Text=Tr("Pack nuevo o existente"),Left=20,Top=12,Width=285},group,new Label{Text=Tr("Nombre de la variante"),Left=20,Top=78,Width=285},name,save});
            dialog.AcceptButton=save;
            string padConfirm=null;
            save.Click+=delegate{
                string groupName=group.Text.Trim(),variant=name.Text.Trim();
                if(groupName.Length==0||variant.Length==0||new[]{"Colores","Duos","Dúos","Eclipse","Borrador"}.Contains(groupName,StringComparer.OrdinalIgnoreCase)){
                    if(padVisible)dialog.Text=Tr("Escribe un nombre propio para el pack y para la variante.");else MessageBox.Show(dialog,Tr("Escribe un nombre propio para el pack y para la variante."));return;
                }
                groupName=packs.Items.Cast<string>().FirstOrDefault(s=>s.Equals(groupName,StringComparison.OrdinalIgnoreCase))??groupName;
                var custom=Items.Skip(Factory).Take(Draft-Factory).ToList();
                int at=custom.FindIndex(row=>row[0]==groupName&&row[1].Equals(variant,StringComparison.OrdinalIgnoreCase));
                if(at>=0){
                    if(padVisible){
                        string choice=groupName+"|"+variant;
                        if(padConfirm!=choice){padConfirm=choice;dialog.Text=Tr("¿Actualizar esta variante?");save.Text=PadText("Confirm","Confirmar","Confirmer");save.Focus();return;}
                    }else if(MessageBox.Show(dialog,Tr("¿Actualizar esta variante?"),Tr("Guardar"),MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                }
                bool preservePerfect=(others||normalMode)&&selected==Draft;string[] entry={groupName,variant,Items[edit][2],Items[edit][3]};
                if(at<0){at=custom.Count;custom.Add(entry);}else custom[at]=entry;
                try{
                    WritePack(custom);


                }catch(Exception err){MessageBox.Show(dialog,err.Message);return;}
                Items=Items.Take(Factory).Concat(custom).Concat(new[]{Items[Draft]}).ToArray();
                if(preservePerfect){selected=perfectIndex=Draft;}if(!packs.Items.Contains(groupName))packs.Items.Add(groupName);
                dialog.Close();Choose(Factory+at);
            };
            PadSave(dialog,group,name,save);
        }
    }
    static Rectangle Cell(int k){return new Rectangle(430+142*(k%4),111+86*(k/4),136,83);}
    int Hit(Point p){
        int menu=MenuHit(p);if(menu!=-2)return menu;
        if(originalBox.Contains(p))return 108;
        if(toggle.Contains(p))return 101;
        if(apply.Contains(p))return 102;
        if(store.Contains(p))return 103;
        if(ringBox.Contains(p))return 104;
        if(sparkBox.Contains(p))return 105;
        if(previous.Contains(p))return 106;
        if(next.Contains(p))return 107;
        if(p.Y>=65&&p.Y<106&&p.X>=431&&p.X<907)return 110+(p.X-431)/119;
        if(Math.Pow(p.X-554,2)+Math.Pow(p.Y-479,2)<=14400)return 120;
        if(Rectangle.Inflate(slider,4,9).Contains(p))return 121;
        for(int i=0;i<8;i++)if(Cell(i).Contains(p))return i;
        return -1;
    }
    void Pick(Point p){
        int h=Hit(p);
        if(h==102||h==103){
            foreach(var box in codes)if(box.ForeColor!=Gold){
                MessageBox.Show(this,Tr("Escribe seis dígitos hexadecimales, por ejemplo #FF3949."),Tr("Color incompleto"));box.Focus();box.SelectAll();return;
            }
        }
        ActiveControl=null;UpdateCodes();
        if(h>=0&&h<8){
            var list=VisibleItems();
            if(h+page*8<list.Length)Choose(list[h+page*8]);
        }else if(h>=110&&h<114)OpenTab(h-110);
        else if(h>=130)MenuClick(h,p);else if(h==100)Replay();
        else if(h==101){alerts=!alerts;pendingNotice=-1;toast.Hide();Save();Invalidate();}
        else if(h==108)RestoreOriginal();
        else if(h==102)Choose(edit);
        else if(h==103)SaveMix();
        else if(h==104||h==105)PickSlot(h-102);
        else if(h==106||h==107){
            page=Math.Max(0,Math.Min((VisibleItems().Length-1)/8,page+(h==106?-1:1)));Invalidate();
        }else if(h==120||h==121){
            dragging=true;sliding=h==121;Capture=true;Change(p);
        }
    }
    
    void Center(Graphics g,string s,Rectangle rect,Color color){
        TextRenderer.DrawText(g,s,Font,rect,color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
    }
    void PanelText(Graphics g,Rectangle rect,string s,bool marked){
        using(var brush=new SolidBrush(marked?Color.FromArgb(141,53,36):Color.FromArgb(50,46,41)))g.FillRectangle(brush,rect);
        Center(g,s,rect,Ivory);
    }
    protected override void OnPaint(PaintEventArgs e){PaintLauncher(e);DrawPad(e.Graphics);}
    void PaintLauncher(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        g.DrawImageUnscaled(landscape,0,0);
        Burst(g,animation.Elapsed.TotalSeconds);
        
        if(e.ClipRectangle.Bottom<=413)return;        DrawMode(g);
        if(e.ClipRectangle.Right<=408)return;
        if(advanced){DrawAdvanced(g);return;}
        if(normalMode){
            for(int j=0;j<5;j++)PanelText(g,SizeBox(j),Tr(SizeLabels[j])+(j>0&&options.Overrides[j-1]!=null?"  •":""),sizeIndex==j||hover==160+j);
        }else{
            if(!others)LabelAt(g,Tr("Paleta de desvíos"),430,14,28,Ivory,true);
            if(!others)TextRenderer.DrawText(g,status,Font,new Rectangle(671,15,327,43),active==selected?Gold:Ash,TextFormatFlags.WordBreak|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
        for(int i=0;i<4;i++){
            Center(g,Tr(new[]{"Colores","Dúos","Eclipse","Mis packs"}[i]),new Rectangle(431+i*119,62,119,38),tab==i||hover==i+110?Ivory:Ash);
            if(tab==i)Stroke(g,Gold,2,438+i*119,101,543+i*119,101);
        }
        var list=VisibleItems();
        if(list.Length>8){
            Center(g,"‹",previous,Ivory);Center(g,"›",next,Ivory);
        }
        if(list.Length==0)Center(g,Tr("Elige dos tonos y pulsa Guardar mezcla para crear tu primer pack."),new Rectangle(431,150,560,66),Ash);
        for(int k=0;k<8&&page*8+k<list.Length;k++){
            int index=list[page*8+k];var rect=Cell(k);
            if(index==Highlight||hover==k){
                using(var brush=new SolidBrush(index==Highlight?Color.FromArgb(65,46,36):Color.FromArgb(44,40,36)))g.FillRectangle(brush,rect);
            }
            Stamp(g,Tone(index,2),Tone(index,3),rect.X+68,rect.Y+28,28);
            Center(g,Title(index),new Rectangle(rect.X,rect.Y+54,136,26),index==Highlight?Gold:Ivory);
        }
        Stroke(g,Color.FromArgb(82,73,60),1,431,291,990,291);
        if(others)for(int j=0;j<2;j++)PanelText(g,SourceBox(j),j==0?Tr("Taller de Sangre"):Tr("Taller de Viento"),windShop==(j==1)||hover==145+j);
        LabelAt(g,others?(windShop?Tr("Taller de color · Viento"):Tr("Taller de color · Sangre")):Tr("Taller de color"),431,303,23,Ivory,true);
        g.DrawImageUnscaled(wheel,433,358);
        int x=554+(int)(Math.Cos(hue)*sat*120),y=479+(int)(Math.Sin(hue)*sat*120);
        Dot(g,Color.Black,x,y,8);Dot(g,Color.White,x,y,6);Dot(g,Tone(edit,slot),x,y,4);
        LabelAt(g,others?(windShop?Tr("Solo se modifica el viento"):Tr("Solo se modifica la sangre")):Tr("Elige una capa y ajusta su tono"),697,368,15,Ash);
        for(int j=2;j<=3;j++){
            var rect=j==2?ringBox:sparkBox;
            using(var bg=new SolidBrush(Color.FromArgb(44,41,37)))g.FillRectangle(bg,rect);
            var col=Tone(edit,j);
            Stamp(g,col,col,rect.X+23,rect.Y+27,17);
            LabelAt(g,others?(j==2?Tr("Color"):Tr("Halo")):j==2?(normalMode?Tr("Destello"):Tr("Anillo")):Tr("Chispas"),rect.X+46,rect.Y+6,14,Ivory);
            
            if(slot==j)Stroke(g,Gold,2,rect.Left,rect.Bottom,rect.Right,rect.Bottom);
        }
        using(var brush=new LinearGradientBrush(slider,Color.Black,Hue(hue,sat,1),0f))g.FillRectangle(brush,slider);
        int sx=slider.X+(int)(value*slider.Width);
        Stroke(g,Ivory,3,sx,483,sx,508);
        PanelText(g,apply,Tr("Aplicar"),hover==102);
        PanelText(g,store,Tr("Guardar mezcla"),true);
        PanelText(g,originalBox,Tr("Restaurar todos los efectos"),hover==108);
        Stroke(g,Color.FromArgb(82,73,60),1,431,613,990,613);
        MenuInstructions(g);
        Center(g,alerts?Tr("Avisos activos"):Tr("Avisos ocultos"),toggle,Gold);
    }
    readonly Font headline=new Font("Georgia",29,GraphicsUnit.Pixel);
    static int ReadLanguage(){
        try{
            if(!File.Exists(Settings))return 0;
            var lines=File.ReadAllLines(Settings);
            if(lines.Length==2)return 1;
            return lines.Length>2?Math.Max(0,Array.IndexOf(languages,lines[2])):0;
        }catch(IOException){return 0;}catch(UnauthorizedAccessException){return 0;}
    }
    ParryLive(){
        language=ReadLanguage();status=Tr("Buscando Sekiro…");
        if(File.Exists(OptionsFile))try{
            var saved=Json.Deserialize<Combination>(File.ReadAllText(OptionsFile));
            if(saved!=null&&saved.Valid())options=saved;
        }catch(Exception err){MessageBox.Show(Tr("No se pudieron leer los ajustes. ")+err.Message);}
        if(File.Exists(Settings))try{
            var lines=File.ReadAllLines(Settings);int index;
            if(lines.Length>=2 && int.TryParse(lines[0],out index)&&index>=0&&index<Draft){
                selected=index;alerts=lines[1]!="False";
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        Text="Parry Live   /   Sekiro";BackColor=Color.FromArgb(22,22,22);
        Font=new Font("Segoe UI",10);DoubleBuffered=true;ClientSize=new Size(1016,662);
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
        SetupLanguages();PaintScenery();MakeWheel();
        var sky=landscape.LockBits(AnimationArea,System.Drawing.Imaging.ImageLockMode.ReadOnly,landscape.PixelFormat);
        try{Marshal.Copy(sky.Scan0,background,0,background.Length);}finally{landscape.UnlockBits(sky);}
        packs.SetBounds(698,306,288,30);
        packs.DropDownStyle=ComboBoxStyle.DropDownList;
        Controls.Add(packs);
        foreach(var row in Items.Skip(Factory).Take(Draft-Factory))if(!packs.Items.Contains(row[0]))packs.Items.Add(row[0]);
        if(packs.Items.Count>0)packs.SelectedIndex=0;
        packs.SelectedIndexChanged+=delegate{page=0;Invalidate();};
        if(options.OriginalPerfect){selected=Draft;Matching(options.PerfectDraft);}
        InitCode(2);InitCode(3);perfectIndex=selected;edit=selected;OpenItem(selected);PickSlot(2);
        MouseMove+=(s,e)=>{
            if(adjusting>=0){Slide(e.X);return;}if(dragging){Change(e.Location);return;}
            int i=Hit(e.Location);
            if(hover!=i){hover=i;Cursor=i<0?Cursors.Default:Cursors.Hand;Invalidate();}
        };
        MouseLeave+=delegate{hover=-1;Invalidate();};
        MouseDown+=(s,e)=>{if(padVisible){padVisible=padAdjust=false;padHex=-1;Invalidate();}if(e.Button==MouseButtons.Left)Pick(e.Location);};
        MouseUp+=delegate{if(adjusting>=0){adjusting=-1;Capture=false;if(normalMode)restoreNormal=true;Commit();}else if(dragging){dragging=false;Capture=false;Replay();}};
        Resize+=delegate{if(WindowState==FormWindowState.Minimized)sequence++;};
        monitor.Tick+=delegate{Poll();};
        Shown+=delegate{
            WatchPads();panelTimer.Tick+=delegate{PanelTick();};panelTimer.Start();SetLogo(selected);Replay();monitor.Start();Sync();
        };
        FormClosing+=(s,e)=>{if(panelOpen&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;HidePanel();}};SetStyle(ControlStyles.ResizeRedraw,true);
        FormClosed+=delegate{
            sequence++;frameBuffer.Dispose();monitor.Dispose();foreach(var tile in miniatures.Values)tile.Dispose();Icon=null;if(liveIcon!=null)liveIcon.Dispose();toast.Dispose();landscape.Dispose();wheel.Dispose();headline.Dispose();
            panelTimer.Dispose();FreePanel();
        };
    }
    [STAThread] static int Main(string[] args){
        SetProcessDPIAware();Application.EnableVisualStyles();
        bool first;
        using(var guard=new Mutex(true,"Local\\ParryLiveSelector",out first)){
            if(first)Application.Run(new ParryLive());
        }
        return 0;
    }
}



















































using System;
using System.Collections.Generic;
using System.Threading;

namespace DirectoryAtlas
{
    // Keys 0..8 stay compatible with 2.x. Classification is metadata-only, including offline files.
    internal static class FileTypes
    {
        public const int Count = 12, Other = 8;
        public static readonly string[] Names = { "视频", "图片", "音频", "文档", "压缩包与镜像", "代码与配置", "程序与系统", "设计与工程", "其他", "数据与模型", "临时与缓存", "字体" };
        static readonly Dictionary<string,int> map = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> sourceFiles = new HashSet<string>(new[] {
            "Makefile","CMakeLists.txt","Dockerfile","Containerfile","Jenkinsfile","Gemfile","Rakefile","Vagrantfile",
            "Procfile","Brewfile","Pipfile","go.mod","go.sum",".gitignore",".gitmodules",".gitattributes",".editorconfig",
            ".dockerignore",".npmrc",".env",".prettierrc",".eslintrc",".babelrc",".bashrc",".zshrc",".vimrc","cargo.lock"
        }, StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> textFiles = new HashSet<string>(new[] {
            "LICENSE","LICENCE","NOTICE","README","COPYING","CHANGELOG","AUTHORS","CONTRIBUTING","TODO","NEWS"
        },StringComparer.OrdinalIgnoreCase);

        static FileTypes()
        {
            Add(0,"mp4 mkv mov avi wmv flv webm m4v mpg mpeg mts m2ts 3gp 3g2 vob rmvb rm f4v ogv insv lrv mxf braw r3d h264 h265 hevc av1 divx asf m2v m4s m3u8 yuv dav mpeg4 m2t qt swf dv");
            Add(1,"jpg jpeg jpe png gif bmp tif tiff webp heic heif raw cr2 cr3 nef nrw arw dng orf rw2 raf svg svgz ico jfif avif avifs jxl apng jp2 j2k exr hdr tga dds xbm xpm icns pcx sr2 srf pef 3fr erf mrw mos kdc x3f hif jxr wdp emf wmf pbm ppm pgm heics");
            Add(2,"mp3 wav flac aac m4a ogg wma ape aiff aif opus mid midi amr dsf dff alac m4b m4p ac3 eac3 dts au caf wv tta tak pcm oga aifc mka mp2 aax ncm qmc0 qmc3 qmcflac kgm vpr silk");
            Add(3,"pdf doc docx docm dot dotx dotm xls xlsx xlsm xlsb xlt xltx ppt pptx pptm pps ppsx potx txt md mdx markdown rst rtf odt ods odp odg csv tsv epub mobi azw azw3 kfx fb2 caj kdh nh wps wpt et ett dps dpt tex bib pages numbers key xps oxps djvu chm one onetoc2 enex xmind opml eml msg pst ost mbox vcf ics srt vtt ass ssa lrc nfo ofd note log org ris csl");
            Add(4,"zip rar 7z gz tgz bz bz2 tbz tbz2 xz txz tar iso img dmg vhd vhdx vmdk vdi qcow qcow2 zst lz lz4 lzma cab wim swm esd arj cpio br deb rpm warc sit zipx pak wud vpk bak bkp tib tibx mrimg afs sparsebundle");
            Add(5,"py pyw pyi ipynb js cjs mjs tsx jsx cts java c cc cxx cpp h hh hxx hpp cs csx go rs rb php swift kt kts m mm r rmd jl sh bash zsh fish ps1 psm1 psd1 bat cmd vbs vb vba fs fsx asm s dart erl ex exs lua pl pm tcl scala groovy gradle pas clj coffee json jsonc json5 xml yaml yml toml ini conf cfg properties env config sql html htm css scss sass less vue svelte astro lock diff patch proto graphql gql xaml axaml resx csproj vcxproj fsproj vbproj sln slnx targets props cmake make mk rc qml cu cuh wgsl glsl frag vert shader hlsl dockerfile reg tf tfvars nix plist");
            Add(6,"exe dll sys msi msp msix msixbundle appx appxbundle apk aab ipa so dylib lib pdb jar war ear class pyc pyo pyd ocx drv cpl efi com scr mui inf cat appref-ms manifest lnk url node wasm dex odex o a dmp mdmp pkg appimage ko ax tlb vsto whl gem addin xll vsix crx");
            Add(7,"psd psb ai indd idml sketch fig xd dwg dxf dwf skp blend blend1 fbx max c4d ma mb stl step stp 3ds prproj aep aepx drp dra fcpx fcpxml veg cpr npr als flp ptx logicx sesx ses aup aup3 cubase eps cdr afdesign afphoto kra sai xcf clip substance sbsar gltf glb dae mtl ply usdz usd abc 3dm ifc rvt rfa sldprt sldasm ipt iam 3mf igs iges dgn gcode unity unitypackage uasset umap lrcat catalog mogrt indt prfpset musx mscz gp gp3 gp4 gp5 gpx rpp ptf");
            Add(9,"sqlite sqlite3 db db3 mdb accdb mdf ndf ldf dbf wal sqlite-wal sqlite-shm parquet avro orc feather arrow h5 hdf hdf5 mat npy npz pkl pickle pt pth ckpt onnx safetensors gguf ggml tflite pb joblib rds rdata dta sav sas7bdat nc fits fit geojson kml kmz shp shx las laz ndjson jsonl bson xpt model weights tensor vec mmap sdf");
            Add(10,"tmp temp part partial crdownload download cache cached lockfile swp swo tmpdownload aria2 td filepart opdownload bc! xltd !ut");
            Add(11,"ttf otf ttc otc woff woff2 fon fnt pfm pfb bdf pcf eot");
        }

        static void Add(int category, string list)
        {
            // Duplicate assignments fail tests instead of silently taking the first mapping.
            foreach (var ext in list.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)) map.Add(ext,category);
        }

        public static string Extension(string name)
        {
            int dot = name.LastIndexOf('.');
            return dot > 0 && dot + 1 < name.Length ? name.Substring(dot + 1).ToLowerInvariant() : "";
        }

        const byte Probed = 1, Source = 2, Stream = 4, Mesh = 8, ObjectCode = 16, Model = 32;
        static byte Context(Entry folder)
        {
            if (folder == null) return 0;
            if (folder.ContextFlags != 0) return folder.ContextFlags;
            byte flags = Probed;
            string path = "/" + folder.Name.ToLowerInvariant() + "/";
            if (path=="/src/" || path=="/scripts/" || path=="/typescript/" || path=="/node_modules/" || path=="/lib/") flags |= Source;
            if (path=="/hls/" || path=="/stream/" || path=="/video/" || path.Contains("视频") || path.Contains("录像")) flags |= Stream;
            if (path=="/debug/" || path=="/release/" || path=="/obj/" || path=="/x64/" || path=="/x86/") flags |= ObjectCode;
            if (path=="/models/" || path.Contains("模型")) flags |= Model;
            foreach (var sibling in folder.Children)
            {
                if (sibling.Folder) continue;
                string n = sibling.Name;
                switch (Extension(n))
                {
                    case "tsx": case "jsx": case "cts": case "vue": flags |= Source; break;
                    case "m3u8": case "m4s": flags |= Stream; break;
                    case "mtl": case "fbx": case "blend": flags |= Mesh; break;
                    case "pdb": case "pch": case "ilk": case "vcxproj": case "lib": case "tlog": flags |= ObjectCode; break;
                    case "gguf": case "safetensors": case "onnx": flags |= Model; break;
                    case "json":
                        if (n.Equals("package.json",StringComparison.OrdinalIgnoreCase) || n.StartsWith("tsconfig",StringComparison.OrdinalIgnoreCase)) flags |= Source;
                        if (n.Equals("tokenizer.json",StringComparison.OrdinalIgnoreCase)) flags |= Model;
                        break;
                }
            }
            return folder.ContextFlags = flags;
        }

        public static int Of(Entry file)
        {
            if (file.Folder) return Dominant(file);
            if (file.CategoryTag != 0) return file.CategoryTag - 1;
            int category = Classify(file.Name,file.Parent,file.Size);
            file.CategoryTag=(byte)(category+1);
            return category;
        }
        public static int Of(string name) { return Classify(name,null,0); }
        static int Classify(string name, Entry folder, long bytes)
        {
            if (String.IsNullOrEmpty(name)) return Other;
            int dot=name.LastIndexOf('.');
            if (dot<=0 || dot==name.Length-1)
                return sourceFiles.Contains(name) ? 5 : textFiles.Contains(name) ? 3 : name==".DS_Store" ? 6 : Other;
            if (name[0]=='~' && name.Length>1 && name[1]=='$') return 10;
            string ext=name.Substring(dot+1);
            int category;
            if (map.TryGetValue(ext,out category)) {
                if (category==5 && name.EndsWith(".td.cfg",StringComparison.OrdinalIgnoreCase)) return 10;
                if (category==3 && name.Equals("CMakeLists.txt",StringComparison.OrdinalIgnoreCase)) return 5;
                if (category==3 && name.Equals("requirements.txt",StringComparison.OrdinalIgnoreCase)) return 5;
                if (category==9 && name.Equals("Thumbs.db",StringComparison.OrdinalIgnoreCase)) return 6;
                return category;
            }
            switch(ext.ToLowerInvariant())
            {
                case "ts":
                    if (name.EndsWith(".d.ts",StringComparison.OrdinalIgnoreCase)) return 5;
                    byte flags=Context(folder);
                    if ((flags&Stream)!=0 && ((flags&Source)==0 || Char.IsDigit(name[dot-1]))) return 0;
                    if ((flags&Source)!=0) return 5;
                    if (bytes>=32L*1024*1024 || (bytes>=65536 && bytes%188==0 && Char.IsDigit(name[dot-1]))) return 0;
                    return 5;
                case "obj":
                    byte obj=Context(folder);
                    return (obj&Mesh)!=0 || (obj&ObjectCode)==0 ? 7 : 6;
                case "bin":
                    if ((Context(folder)&Model)!=0 || name.StartsWith("pytorch_model",StringComparison.OrdinalIgnoreCase)) return 9;
                    return Other;
                case "001": case "002": case "003":
                    if (name.IndexOf(".7z.",StringComparison.OrdinalIgnoreCase)>0 || name.IndexOf(".zip.",StringComparison.OrdinalIgnoreCase)>0) return 4;
                    return Other;
            }
            if (sourceFiles.Contains(name) || name.StartsWith(".env.",StringComparison.OrdinalIgnoreCase)) return 5;
            if (name.EndsWith(".td.cfg",StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tmp~",StringComparison.OrdinalIgnoreCase)) return 10;
            return Other;
        }

        public static string Basis(Entry item)
        {
            if (item.Folder) return "按已列文件的逻辑大小汇总";
            var ext=Extension(item.Name);
            if (Of(item)==Other) return "缺少可靠线索，未猜测用途";
            if (ext=="ts" || ext=="obj" || ext=="bin") return "按文件名、大小与同目录线索推断";
            return String.IsNullOrEmpty(ext) || sourceFiles.Contains(item.Name) ? "按常用文件名识别" : "按扩展名与文件名识别";
        }
        public static int OfKind(string kind)
        {
            if (String.IsNullOrEmpty(kind)) return Other;
            int category=Array.IndexOf(Names,kind);
            if (category>=0) return category;
            int space=kind.IndexOf(' ');
            return Of("x."+(space>0 ? kind.Substring(0,space) : kind));
        }

        // The tree post-order pass calls this in the same loop that computes subtree totals.
        internal static void Accumulate(long[] sum, Entry item)
        {
            if (!item.Folder) sum[Of(item)] += item.Size;
            else if (item.TypeBytes!=null) for (int k=0;k<Count;k++) sum[k] += item.TypeBytes[k];
        }

        public static int Dominant(Entry item)
        {
            if (item==null) return Other;
            if (!item.Folder) return Of(item);
            if (item.TypeBytes==null) return Other;
            int best=Other; long most=0;
            for (int k=0;k<Count;k++) if (item.TypeBytes[k]>most) {most=item.TypeBytes[k];best=k;}
            return best;
        }

        // Never label a mostly unknown/mixed directory after a single small known file.
        public static int FolderCategory(Entry folder)
        {
            if (folder.Size<=0 || folder.TypeBytes==null) return -1;
            int k=Dominant(folder);
            return k!=Other && folder.TypeBytes[k] >= .55 * folder.Size ? k : -1;
        }
        public static string FolderKind(Entry folder)
        {
            if (folder.Parent==null) return "根目录";
            if (folder.Size==0) return folder.Exact ? (folder.FileCount==0 ? "无文件目录" : "零字节目录") : "明细不足";
            long known=0;
            if (folder.TypeBytes!=null) foreach (long n in folder.TypeBytes) known+=n;
            if (known < .55 * folder.Size) return "明细不足";
            int k=FolderCategory(folder);
            return (k<0 ? "混合目录" : Names[k]+"目录") + (!folder.Exact || known < folder.Size ? " · 已列部分" : "");
        }
    }
}

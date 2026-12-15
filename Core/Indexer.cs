using System.Security.Cryptography;
using TesseractOCR;
using TesseractOCR.Enums;
using TesseractOCR.Pix;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EkranArsivi.Core;

public sealed record ScanProgress(int Done,int Total,string Path,string? Error=null);
public sealed record ScanSummary(int Processed,int Failed,IReadOnlyList<string> FailedFiles);

public sealed class Indexer(ArchiveStore store)
{
    public const string IndexVersion="tessdata-best-2x-v2";
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff", ".webp" };
    public async Task<ScanSummary> ScanAsync(IReadOnlyList<string> roots, IProgress<ScanProgress> progress, CancellationToken token)
    {
        var tessPath=Path.Combine(AppContext.BaseDirectory,"tessdata");
        if(!File.Exists(Path.Combine(tessPath,"tur.traineddata")) || !File.Exists(Path.Combine(tessPath,"eng.traineddata"))) throw new FileNotFoundException("OCR dil dosyaları bulunamadı. tessdata klasörü uygulama dosyalarıyla birlikte olmalı.");
        return await Task.Run(async ()=>
        {
            var files=new List<string>();var failedFiles=new List<string>();
            foreach(var root in roots)
            {
                token.ThrowIfCancellationRequested();if(!Directory.Exists(root)){failedFiles.Add($"{root}: klasör bulunamadı");continue;}
                try{files.AddRange(Directory.EnumerateFiles(root,"*",new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint}).Where(p=>Extensions.Contains(Path.GetExtension(p))));}
                catch(Exception ex){failedFiles.Add($"{root}: {ex.Message}");}
            }
            using var engine=new Engine(tessPath,new List<Language>{Language.Turkish,Language.English},EngineMode.LstmOnly);
            var done=0;
            foreach(var file in files)
            {
                token.ThrowIfCancellationRequested();
                string? fileError=null;
                try
                {
                    var info=new FileInfo(file); if(await store.IsCurrentAsync(file,info.LastWriteTimeUtc,info.Length,IndexVersion)){done++;progress.Report(new(done,files.Count,file));continue;} var hash=await HashAsync(file,token); string text="";
                    text=RecognizeScreenshot(engine,file);
                    await store.UpsertAsync(file,hash,text,info.LastWriteTimeUtc,info.Length,IndexVersion);
                }
                catch(OperationCanceledException){throw;} catch(Exception ex){fileError=ex.Message;failedFiles.Add($"{file}: {ex.Message}");}
                done++;progress.Report(new(done,files.Count,file,fileError));
            }
            return new ScanSummary(done,failedFiles.Count,failedFiles);
        },token);
    }
    private static async Task<string> HashAsync(string file,CancellationToken token)
    {
        await using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1024*128,FileOptions.Asynchronous|FileOptions.SequentialScan);
        var hash=await SHA256.HashDataAsync(stream,token); return Convert.ToHexString(hash);
    }
    private static string RecognizeScreenshot(Engine engine,string path)
    {
        try
        {
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            if(decoder.Frames.Count==0)return RecognizeWholeImage(engine,path);
            var frame=decoder.Frames[0];
            // Modest screenshots benefit from upscaling; cap the resulting bitmap at ~8 MP
            // so very large captures do not create excessive temporary memory pressure.
            var scale=Math.Max(1d,Math.Min(2d,Math.Sqrt(8_000_000d/(frame.PixelWidth*(double)frame.PixelHeight))));
            BitmapSource source=frame;
            if(scale>1.01)source=new TransformedBitmap(frame,new ScaleTransform(scale,scale));
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(source));
            using var memory=new MemoryStream();encoder.Save(memory);
            using var pix=Image.LoadFromMemory(memory.ToArray());using var page=engine.Process(pix);
            return page.Text?.Trim()??"";
        }
        catch(Exception ex) when(ex is not OutOfMemoryException){return RecognizeWholeImage(engine,path);}
    }
    private static string RecognizeWholeImage(Engine engine,string path)
    {
        using var image=Image.LoadFromFile(path);using var page=engine.Process(image);return page.Text?.Trim()??"";
    }
}

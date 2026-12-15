using EkranArsivi.Core;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EkranArsivi;

public partial class MainWindow : Window
{
    private readonly ArchiveStore _store=new();
    private readonly Indexer _indexer;
    private readonly ObservableCollection<ScreenshotCard> _cards=[];
    private readonly DispatcherTimer _debounce;
    private CancellationTokenSource? _scanCts;
    private ScreenshotCard? _selected;
    private string _mode="all";
    private string? _folderScope;
    private bool _busy;
    private bool _canGoNext;
    private int _pageIndex;
    private int _queryGeneration;
    private const int PageSize=120;
    private readonly List<FileSystemWatcher> _watchers=[];
    private readonly DispatcherTimer _watchDebounce;
    private readonly SemaphoreSlim _thumbLimiter=new(4);
    public MainWindow()
    {
        InitializeComponent(); _indexer=new(_store); Results.ItemsSource=_cards;
        _debounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(280)}; _debounce.Tick+=async (_,_)=>{_debounce.Stop();await RefreshAsync();};
        _watchDebounce=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};_watchDebounce.Tick+=async (_,_)=>{_watchDebounce.Stop();if(_busy)_watchDebounce.Start();else await StartScanAsync();};
        Loaded+=async (_,_)=>{UpdateNavigationState();await LoadFoldersAsync(); await RefreshAsync();};
        Closed+=(_,_)=>{foreach(var watcher in _watchers)watcher.Dispose();_scanCts?.Cancel();};
        PreviewKeyDown+=(s,e)=>
        {
            if(e.Key==Key.K&&(Keyboard.Modifiers&ModifierKeys.Control)!=0)
            {
                OpenSearch();e.Handled=true;
            }
            else if(e.Key==Key.Escape&&SearchPanel.Visibility==Visibility.Visible)
            {
                _=CloseSearchAsync();e.Handled=true;
            }
        };
    }
    private async Task LoadFoldersAsync(){var folders=await _store.GetFoldersAsync();FolderList.ItemsSource=folders;ResetWatchers(folders);}
    private void ResetWatchers(IEnumerable<string> folders)
    {
        foreach(var watcher in _watchers)watcher.Dispose();_watchers.Clear();
        foreach(var folder in folders.Where(Directory.Exists))try
        {
            var watcher=new FileSystemWatcher(folder){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size,InternalBufferSize=32*1024};
            FileSystemEventHandler changed=(_,_)=>Dispatcher.BeginInvoke(()=>{StatusText.Text="Klasörde değişiklik algılandı; güncel tutuluyor…";_watchDebounce.Stop();_watchDebounce.Start();});
            RenamedEventHandler renamed=(_,e)=>{_ = MarkDeletedAsync(e.OldFullPath);Dispatcher.BeginInvoke(()=>{StatusText.Text="Klasörde değişiklik algılandı; güncel tutuluyor…";_watchDebounce.Stop();_watchDebounce.Start();});};
            FileSystemEventHandler deleted=(_,e)=>{_ = MarkDeletedAsync(e.FullPath);};
            watcher.Created+=changed;watcher.Changed+=changed;watcher.Deleted+=deleted;watcher.Renamed+=renamed;
            watcher.Error+=(_,e)=>_ = RecoverWatcherAsync(folder,e.GetException());_watchers.Add(watcher);watcher.EnableRaisingEvents=true;
        }catch(Exception ex){StatusText.Text=$"Klasör izlenemiyor: {Path.GetFileName(folder)} · {ex.Message}";}
    }
    private async Task MarkDeletedAsync(string path){await _store.SetMissingAsync(path);await Dispatcher.InvokeAsync(()=>{StatusText.Text="Bir görsel taşınmış veya silinmiş; eksik kayıtlar bölümünde bulabilirsin.";_ = RefreshAsync();});}
    private async Task RecoverWatcherAsync(string folder,Exception? error)
    {
        await Dispatcher.InvokeAsync(()=>StatusText.Text=$"Klasör değişiklikleri yeniden taranıyor: {Path.GetFileName(folder)}");
        var folders=await _store.GetFoldersAsync();await Dispatcher.InvokeAsync(()=>ResetWatchers(folders));
        await Dispatcher.InvokeAsync(()=>{_watchDebounce.Stop();_watchDebounce.Start();});
    }
    private async Task RefreshAsync(bool resetPage=true)
    {
        var generation=++_queryGeneration;
        if(resetPage)_pageIndex=0;
        try
        {
            _cards.Clear();_canGoNext=false;
            var items=await _store.SearchAsync(SearchBox.Text,_mode,PageSize+1,_pageIndex*PageSize,_folderScope);
            if(generation!=_queryGeneration)return;
            _canGoNext=items.Count>PageSize;var pageItems=items.Take(PageSize).ToArray();
            foreach(var item in pageItems){var card=new ScreenshotCard(item);_cards.Add(card);_=LoadThumbAsync(card);}
            CountText.Text=$"{pageItems.Length} görsel";PageText.Text=$"Sayfa {_pageIndex+1}";PreviousPageButton.Visibility=_pageIndex>0?Visibility.Visible:Visibility.Collapsed;NextPageButton.Visibility=_canGoNext?Visibility.Visible:Visibility.Collapsed;
            EmptyState.Visibility=pageItems.Length==0?Visibility.Visible:Visibility.Collapsed;
            if(pageItems.Length==0) EmptyTitle.Text=_mode=="missing"?"Eksik dosya kaydı yok":string.IsNullOrWhiteSpace(SearchBox.Text)?"Henüz arşivde görsel yok":"Aramana uygun sonuç bulunamadı";
            ResultTitle.Text=_mode switch{"favorites"=>"Favorilerin","duplicates"=>"Aynı dosyanın kopyaları","today"=>"Bugün güncellenenler","missing"=>"Dosyası bulunamayanlar",_=>_folderScope is not null?"Klasör içindekiler":string.IsNullOrWhiteSpace(SearchBox.Text)?"Son eklenenler":"Arama sonuçları"};
            if(_cards.Count==0)ClearSelection();
            else if(_selected is null||_cards.All(card=>card.Item.Id!=_selected.Item.Id))await SelectCardAsync(_cards[0]);
        }catch(Exception ex){if(generation==_queryGeneration)StatusText.Text="Arşiv okunamadı: "+ex.Message;}
    }
    private async void PreviousPage_Click(object sender,RoutedEventArgs e)
    {
        if(_pageIndex==0)return;_pageIndex--;await RefreshAsync(false);
    }
    private async void NextPage_Click(object sender,RoutedEventArgs e){if(!_canGoNext)return;_pageIndex++;await RefreshAsync(false);}
    private async Task LoadThumbAsync(ScreenshotCard card)
    {
        var entered=false;
        try
        {
            await _thumbLimiter.WaitAsync();entered=true;
            if(!File.Exists(card.Item.Path))return;
            var image=await Task.Run(()=>ReadBitmap(card.Item.Path,420));
            await Dispatcher.InvokeAsync(()=>card.Thumb=image);
        }catch{}finally{if(entered)_thumbLimiter.Release();}
    }
    private static BitmapImage ReadBitmap(string path,int decodeWidth)
    {
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        var bmp=new BitmapImage();bmp.BeginInit();bmp.StreamSource=stream;bmp.DecodePixelWidth=decodeWidth;bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;bmp.EndInit();bmp.Freeze();return bmp;
    }
    private void Search_TextChanged(object sender,TextChangedEventArgs e){SearchPlaceholder.Visibility=string.IsNullOrEmpty(SearchBox.Text)?Visibility.Visible:Visibility.Collapsed;_debounce.Stop();_debounce.Start();}
    private async void Search_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter){_debounce.Stop();await RefreshAsync();}}
    private void OpenSearch()
    {
        SearchPanel.Visibility=Visibility.Visible;
        SearchToggleButton.Background=(Brush)FindResource("Hover");
        SearchToggleButton.BorderBrush=(Brush)new BrushConverter().ConvertFromString("#3A4658")!;
        SearchBox.Focus();SearchBox.SelectAll();
    }
    private async void SearchToggle_Click(object sender,RoutedEventArgs e)
    {
        if(SearchPanel.Visibility==Visibility.Visible)await CloseSearchAsync();
        else OpenSearch();
    }
    private async Task CloseSearchAsync()
    {
        _debounce.Stop();SearchBox.Clear();SearchPanel.Visibility=Visibility.Collapsed;
        SearchToggleButton.ClearValue(Button.BackgroundProperty);SearchToggleButton.ClearValue(Button.BorderBrushProperty);
        Keyboard.ClearFocus();await RefreshAsync();
    }
    private void SetMode(string mode){_mode=mode;_folderScope=null;UpdateNavigationState();}
    private void UpdateNavigationState()
    {
        var accent=(Brush)new BrushConverter().ConvertFromString("#91B9FF")!;
        var active=(Brush)new BrushConverter().ConvertFromString("#1A2638")!;
        var activeBorder=(Brush)new BrushConverter().ConvertFromString("#2A3F5B")!;
        var idle=(Brush)FindResource("Text");
        void Paint(Button button,bool selected){button.Background=selected?active:Brushes.Transparent;button.BorderBrush=selected?activeBorder:Brushes.Transparent;button.Foreground=selected?accent:idle;button.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;}
        Paint(AllButton,_mode=="all");Paint(FavoritesNavButton,_mode=="favorites");Paint(DuplicatesNavButton,_mode=="duplicates");Paint(TodayNavButton,_mode=="today");Paint(MissingNavButton,_mode=="missing");
    }
    private async void All_Click(object sender,RoutedEventArgs e){SetMode("all");await RefreshAsync();}
    private async void Favorites_Click(object sender,RoutedEventArgs e){SetMode("favorites");await RefreshAsync();}
    private async void Duplicates_Click(object sender,RoutedEventArgs e){SetMode("duplicates");await RefreshAsync();}
    private async void Today_Click(object sender,RoutedEventArgs e){SetMode("today");await RefreshAsync();}
    private async void Missing_Click(object sender,RoutedEventArgs e){SetMode("missing");await RefreshAsync();}
    private void Folder_Click(object sender,RoutedEventArgs e){if(sender is Button b&&b.Tag is string folder){_folderScope=Path.TrimEndingDirectorySeparator(folder)+Path.DirectorySeparatorChar;StatusText.Text=$"Klasör: {folder}";_mode="all";UpdateNavigationState();_ = RefreshAsync();}}
    private async void AddFolder_Click(object sender,RoutedEventArgs e)
    {
        var picker=new OpenFolderDialog{Title="Arşive eklenecek ekran görüntüsü klasörünü seç",Multiselect=true};
        if(picker.ShowDialog(this)!=true)return;
        foreach(var folder in picker.FolderNames)await _store.AddFolderAsync(folder);
        await LoadFoldersAsync(); StatusText.Text="Klasör eklendi. Tarama başlatılıyor…"; await StartScanAsync();
    }
    private async void RemoveFolder_Click(object sender,RoutedEventArgs e){if(sender is Button b&&b.Tag is string path){await _store.RemoveFolderAsync(path);await LoadFoldersAsync();StatusText.Text="Klasör izleme listesinden çıkarıldı; mevcut indeks silinmedi.";}}
    private async void Scan_Click(object sender,RoutedEventArgs e)=>await StartScanAsync();
    private async Task StartScanAsync()
    {
        if(_busy){_scanCts?.Cancel();return;}
        var roots=await _store.GetFoldersAsync();if(roots.Count==0){StatusText.Text="Önce taranacak klasörü ekle.";return;}
        _busy=true;_scanCts=new();Progress.Visibility=Visibility.Visible;StatusText.Text="Görseller taranıyor; OCR tamamen bu bilgisayarda çalışıyor.";
        var progress=new Progress<ScanProgress>(p=>StatusText.Text=p.Error is null?$"Taranıyor  {p.Done:N0}/{p.Total:N0}  ·  {Path.GetFileName(p.Path)}":$"Okunamadı  {Path.GetFileName(p.Path)}  ·  {p.Done:N0}/{p.Total:N0}");
        try{var summary=await _indexer.ScanAsync(roots,progress,_scanCts.Token);StatusText.ToolTip=summary.Failed>0?string.Join(Environment.NewLine,summary.FailedFiles):null;StatusText.Text=summary.Failed==0?"Tarama tamamlandı. Görsellerin metinleri aranabilir durumda.":$"Tarama tamamlandı; {summary.Failed} öğe okunamadı. Ayrıntı için durumu beklet.";}
        catch(OperationCanceledException){StatusText.Text="Tarama durduruldu.";}
        catch(Exception ex){StatusText.Text="Tarama başlayamadı: "+ex.Message;}
        finally{_busy=false;Progress.Visibility=Visibility.Collapsed;_scanCts.Dispose();_scanCts=null;await RefreshAsync();}
    }
    private async void Result_Click(object sender,RoutedEventArgs e)
    {
        if(sender is not Button{Tag:ScreenshotCard card})return;await SelectCardAsync(card);
    }
    private async Task SelectCardAsync(ScreenshotCard card)
    {
        _selected=card;DetailName.Text=card.Name;DetailMeta.Text=$"{card.Item.Modified.ToLocalTime():g}  ·  {Path.GetFileName(card.Item.Path)}";DetailMeta.ToolTip=card.Item.Path;
        OcrBox.Text=card.Item.OcrText;TagsBox.Text=card.Item.Tags;NoteBox.Text=card.Item.Note;SyncFavoriteButton();PreviewImage.Source=null;PreviewPlaceholder.Visibility=Visibility.Visible;
        try{var bmp=await Task.Run(()=>ReadBitmap(card.Item.Path,1600));if(_selected?.Item.Id==card.Item.Id){PreviewImage.Source=bmp;PreviewPlaceholder.Visibility=Visibility.Collapsed;}}
        catch{if(_selected?.Item.Id==card.Item.Id){PreviewImage.Source=null;PreviewPlaceholder.Visibility=Visibility.Visible;}}
    }
    private void ClearSelection()
    {
        _selected=null;PreviewImage.Source=null;PreviewPlaceholder.Visibility=Visibility.Visible;DetailName.Text="Görsel seç";DetailMeta.Text="Seçtiğin görselin ayrıntıları burada görünür.";DetailMeta.ToolTip=null;
        OcrBox.Clear();TagsBox.Clear();NoteBox.Clear();FavoriteButton.Content="☆";FavoriteButton.Foreground=(Brush)FindResource("Muted");
    }
    private void SyncFavoriteButton(){if(_selected is null)return;FavoriteButton.Content=_selected.Item.Favorite?"★":"☆";FavoriteButton.Foreground=_selected.FavoriteBrush;FavoriteButton.ToolTip=_selected.Item.Favorite?"Favorilerden çıkar":"Favorilere ekle";}
    private async Task ToggleFavoriteAsync(ScreenshotItem item)
    {
        var favorited=!item.Favorite;await _store.SetFavoriteAsync(item.Id,favorited);
        if(_selected?.Item.Id==item.Id){_selected=new ScreenshotCard(_selected.Item with{Favorite=favorited});SyncFavoriteButton();}
        StatusText.Text=favorited?"Favorilere eklendi.":"Favorilerden çıkarıldı.";
        await RefreshAsync(false);if(_cards.Count==0&&_pageIndex>0){_pageIndex--;await RefreshAsync(false);}
    }
    private async void FavoriteCard_Click(object sender,RoutedEventArgs e){e.Handled=true;if(sender is Button{Tag:ScreenshotCard card})await ToggleFavoriteAsync(card.Item);}
    private async void Favorite_Click(object sender,RoutedEventArgs e){if(_selected is not null)await ToggleFavoriteAsync(_selected.Item);}
    private async void SaveDetails_Click(object sender,RoutedEventArgs e){if(_selected is null)return;await _store.SaveDetailsAsync(_selected.Item.Id,TagsBox.Text.Trim(),NoteBox.Text.Trim());StatusText.Text="Etiket ve not kaydedildi.";await RefreshAsync();}
    private void Open_Click(object sender,RoutedEventArgs e)=>OpenSelected(false);
    private void Reveal_Click(object sender,RoutedEventArgs e)=>OpenSelected(true);
    private void OpenSelected(bool reveal)
    {
        if(_selected is null||!File.Exists(_selected.Item.Path))return;
        try{Process.Start(new ProcessStartInfo{FileName=reveal?"explorer.exe":_selected.Item.Path,Arguments=reveal?$"/select,\"{_selected.Item.Path}\"":"",UseShellExecute=true});}catch{}
    }
}

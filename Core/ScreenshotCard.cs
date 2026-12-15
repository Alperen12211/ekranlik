using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using System.Windows.Media;

namespace EkranArsivi.Core;

public sealed class ScreenshotCard(ScreenshotItem item) : INotifyPropertyChanged
{
    public ScreenshotItem Item { get; } = item;
    public string Name => Item.Name;
    public string Snippet => string.IsNullOrWhiteSpace(Item.Snippet) ? "Metin bulunamadı · görsel yine de arşivlendi" : Item.Snippet;
    public string DateText => Item.Modified.ToLocalTime().ToString("d MMM yyyy  ·  HH:mm");
    public string FavoriteMark => Item.Favorite ? "★" : "☆";
    public Brush FavoriteBrush => Item.Favorite ? Brushes.DarkGoldenrod : Brushes.Gray;
    private BitmapImage? _thumb;
    public BitmapImage? Thumb { get => _thumb; set { _thumb=value; OnPropertyChanged(); } }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName]string? name=null)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
}

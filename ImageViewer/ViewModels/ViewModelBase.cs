using System.ComponentModel;
using System.Diagnostics;

namespace ImageViewer.ViewModels;

public class ViewModelBase : INotifyPropertyChanged, IDisposable
{
    private const bool ThrowOnInvalidPropertyName = true;

    private readonly string? _displayName;

    public string DisplayName
    {
        get => _displayName ?? "";
        init
        {
            if (value == _displayName) return;
            _displayName = value;
            OnPropertyChanged(nameof(DisplayName));
        }
    }

    public void Dispose()
    {
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnDispose()
    {
    }

    protected virtual void OnPropertyChanged(string propertyName)
    {
        VerifyPropertyName(propertyName);
        var handler = PropertyChanged;
        if (handler == null) return;
        var e = new PropertyChangedEventArgs(propertyName);
        handler(this, e);
    }

    [Conditional("DEBUG")]
    [DebuggerStepThrough]
    public void VerifyPropertyName(string propertyName)
    {
        // Verify that the property name matches a real, 
        // public, instance property on this object. 
        if (TypeDescriptor.GetProperties(this)[propertyName] != null) return;
        var msg = "Invalid property name: " + propertyName;
        if (ThrowOnInvalidPropertyName)
            throw new Exception(msg);
    }
}
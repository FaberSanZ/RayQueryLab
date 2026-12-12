namespace RayQueryLab.UI.Controls;

public abstract class UIToggleControl : UIElement
{
    private bool _isChecked;

    public event Action<bool>? CheckedChanged;

    protected override bool AcceptsPointer => true;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value) return;

            _isChecked = value;
            CheckedChanged?.Invoke(value);
        }
    }

    internal override void OnClick()
    {
        IsChecked = !IsChecked;
    }
}
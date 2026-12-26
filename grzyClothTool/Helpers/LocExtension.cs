using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace grzyClothTool.Helpers
{
    /// <summary>
    /// Bridges the static Lang class to WPF bindings. All {lex:Loc} bindings share this
    /// instance and automatically re-evaluate when the language changes.
    /// </summary>
    public class LangProxy : INotifyPropertyChanged
    {
        public static LangProxy Instance { get; } = new();

        public string this[string key] => Lang.T(key);

        public event PropertyChangedEventHandler PropertyChanged;

        private LangProxy()
        {
            Lang.LanguageChanged += () =>
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
        }
    }

    /// <summary>
    /// XAML markup extension for translations: {lex:Loc Settings} or {lex:Loc Key=Settings}.
    /// </summary>
    public class LocExtension : MarkupExtension
    {
        public string Key { get; set; }

        public LocExtension() { }

        public LocExtension(string key) => Key = key;

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var binding = new Binding($"[{Key}]")
            {
                Source = LangProxy.Instance,
                Mode = BindingMode.OneWay,
            };
            return binding.ProvideValue(serviceProvider);
        }
    }
}

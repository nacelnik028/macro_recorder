using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Makra
{
    /// <summary>Tlacitko, ktere po kliknuti nabidne seznam hodnot a vybranou ukazuje.</summary>
    public class PickButton : Button
    {
        private readonly TextBlock _text = new TextBlock { MaxWidth = 250, TextTrimming = TextTrimming.CharacterEllipsis };
        private string _value;

        /// <summary>Nabidka: hodnota a jeji popis.</summary>
        public Func<List<KeyValuePair<string, string>>> Choices { get; set; }

        /// <summary>Co je na tlacitku, kdyz nic neni vybrane.</summary>
        public string EmptyText { get; set; }

        /// <summary>Co stoji v nabidce, kdyz je prazdna.</summary>
        public string NoChoices { get; set; }

        /// <summary>Uzivatel vybral z nabidky.</summary>
        public event Action<string> Picked;

        public PickButton()
        {
            EmptyText = "Vybrat…";
            Tag = "\uE70D";
            Content = _text;
            SetResourceReference(StyleProperty, typeof(Button));
            Loaded += (s, e) => ShowValue();
        }

        public string Value
        {
            get { return _value; }
            set
            {
                _value = string.IsNullOrWhiteSpace(value) ? null : value;
                ShowValue();
            }
        }

        private void ShowValue() { _text.Text = _value ?? EmptyText; }

        protected override void OnClick()
        {
            base.OnClick();
            var menu = new ContextMenu { PlacementTarget = this, Placement = PlacementMode.Bottom };
            var choices = Choices == null ? new List<KeyValuePair<string, string>>() : Choices();
            if (choices.Count == 0) menu.Items.Add(new MenuItem { Header = NoChoices, IsEnabled = false });
            foreach (var c in choices)
            {
                string value = c.Key;
                var item = new MenuItem
                {
                    // TextBlock, aby se podtrzitko nebralo jako klavesova zkratka
                    Header = new TextBlock { Text = c.Value },
                    Tag = string.Equals(value, _value, StringComparison.OrdinalIgnoreCase) ? "\uE73E" : null
                };
                item.Click += (s, e) =>
                {
                    Value = value;
                    var h = Picked;
                    if (h != null) h(value);
                };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }
    }
}

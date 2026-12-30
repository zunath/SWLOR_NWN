namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    // The binds of the Tiles tab's menu buttons, one set per line of AreaEditorToolMenu: whether the line
    // is the one in use, whether the tileset offers it, and why not. The window layout names each bind,
    // so each needs a property of its own.
    public partial class DMAreaEditorViewModel
    {
        public bool Menu0Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu1Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu2Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu3Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu4Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu5Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu6Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu7Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu8Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu9Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu10Toggled { get => Get<bool>(); set => Set(value); }
        public bool Menu11Toggled { get => Get<bool>(); set => Set(value); }

        public bool Menu0Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu1Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu2Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu3Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu4Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu5Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu6Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu7Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu8Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu9Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu10Enabled { get => Get<bool>(); set => Set(value); }
        public bool Menu11Enabled { get => Get<bool>(); set => Set(value); }

        public string Menu0Why { get => Get<string>(); set => Set(value); }
        public string Menu1Why { get => Get<string>(); set => Set(value); }
        public string Menu2Why { get => Get<string>(); set => Set(value); }
        public string Menu3Why { get => Get<string>(); set => Set(value); }
        public string Menu4Why { get => Get<string>(); set => Set(value); }
        public string Menu5Why { get => Get<string>(); set => Set(value); }
        public string Menu6Why { get => Get<string>(); set => Set(value); }
        public string Menu7Why { get => Get<string>(); set => Set(value); }
        public string Menu8Why { get => Get<string>(); set => Set(value); }
        public string Menu9Why { get => Get<string>(); set => Set(value); }
        public string Menu10Why { get => Get<string>(); set => Set(value); }
        public string Menu11Why { get => Get<string>(); set => Set(value); }
    }
}

namespace ShipsWater
{
    // Duck-typed tag read by the BepInEx ConfigurationManager UI. ConfigurationManager reflects
    // over each config entry's tags looking for fields by name and copies every non-null one onto
    // its own setting entry, so no assembly reference is needed - only the field names must match.
    // Checked against the installed ConfigurationManager.dll (Workshop 3745492729): its
    // SettingEntryBase has Browsable (bool?), DispName (string), Order (int), Category (string),
    // IsAdvanced (bool?) and HideDefaultButton (bool). A null field leaves the manager's default.
    //
    // DispName and Category change only what the panel shows. The saved section and key never
    // change, because a renamed key or moved section loses every saved value.
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable;          // false hides the entry (the internal Config Version stamp)
        public string DispName;          // on-screen name; the key keeps its saved name
        public int? Order;               // higher shows first inside a category; ties sort by name
        public string Category;          // on-screen section; the saved section is unchanged
        public bool? IsAdvanced;         // hidden until the panel's "Advanced settings" box is ticked
        public bool? HideDefaultButton;  // no "Reset" button; used on the self-resetting triggers
    }
}

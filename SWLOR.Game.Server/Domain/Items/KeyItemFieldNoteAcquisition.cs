namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// How an incubation field note is acquired, as <see cref="IKeyItemFieldNoteLookup"/> tells the key item icons. The names and values
    /// are those of <c>FieldNoteAcquisitionType</c>, which the field note service converts from.
    /// </summary>
    public enum KeyItemFieldNoteAcquisition
    {
        Invalid = 0,
        RareSpawnDrop = 1,
        BossDrop = 2,
        Store = 3,
    }
}

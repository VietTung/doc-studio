using System.Runtime.Serialization;

namespace DocumentExtraction.Pdf.Template
{
    /// <summary>
    /// Which corner a template's region coordinates are measured from. This says nothing about which PDF library
    /// reads the template.
    ///
    /// <para><b>Stored forms are fixed.</b> Saved templates hold this as a number in JSON (0, 1) and as a name in XML
    /// (<c>TopLeft</c>, <c>PDFiumOxide</c>). The numbers,
    /// the stored names and the data-contract name below must not change, or saved templates stop loading or are
    /// read in the wrong space.</para>
    /// </summary>
    [DataContract(Name = "ExtractorClient")]
    public enum RegionCoordinates
    {
        /// <summary>
        /// Origin top-left, Y grows downward: screen space. Regions are flipped once to
        /// <see cref="BottomLeft"/> when the template is loaded (<c>FlipRegionCoordinates</c>). A template with no value
        /// at all pre-dates the field and is read as this.
        /// </summary>
        [EnumMember]
        TopLeft = 0,

        /// <summary>
        /// Origin bottom-left, Y grows upward, a box's Y is its bottom edge: PDF-native points, what every reader
        /// returns and every region in the engine uses.
        /// </summary>
        [EnumMember(Value = "PDFiumOxide")]
        BottomLeft = 1,
    }
}

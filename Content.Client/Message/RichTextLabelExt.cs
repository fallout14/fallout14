using Content.Client.Guidebook.Richtext; // FT14
using Content.Client.UserInterface.RichText; // FT14
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText; // FT14
using Robust.Shared.Utility;

namespace Content.Client.Message;

public static class RichTextLabelExt
{
    // FT14 Begin: the engine's default tag list leaves out [font], which then silently does nothing
    /// <summary>
    ///     Tags allowed in content labels. Excludes links, since these labels can contain text from players.
    /// </summary>
    public static readonly Type[] AllowedTags =
    [
        typeof(BoldItalicTag),
        typeof(BoldTag),
        typeof(BulletTag),
        typeof(ColorTag),
        typeof(FontTag),
        typeof(HeadingTag),
        typeof(ItalicTag),
        typeof(KeyBindTag),
        typeof(ScrambleTag),
    ];
    // FT14 End

     /// <summary>
     ///    Sets the labels markup.
     /// </summary>
     /// <remarks>
     ///    Invalid markup will cause exceptions to be thrown. Don't use this for user input!
     /// </remarks>
    public static RichTextLabel SetMarkup(this RichTextLabel label, string markup)
    {
        label.SetMessage(FormattedMessage.FromMarkup(markup), AllowedTags); // FT14
        return label;
    }

     /// <summary>
     ///    Sets the labels markup.<br/>
     ///    Uses <c>FormatedMessage.FromMarkupPermissive</c> which treats invalid markup as text.
     /// </summary>
    public static RichTextLabel SetMarkupPermissive(this RichTextLabel label, string markup)
    {
        label.SetMessage(FormattedMessage.FromMarkupPermissive(markup), AllowedTags); // FT14
        return label;
    }
}

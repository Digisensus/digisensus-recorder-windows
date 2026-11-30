using System.Windows.Markup;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

[MarkupExtensionReturnType(typeof(string))]
public sealed class T(string english) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(english);
}

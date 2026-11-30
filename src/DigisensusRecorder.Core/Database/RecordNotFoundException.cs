using System.Globalization;

namespace DigisensusRecorder.Core;

public sealed class RecordNotFoundException(string table, long? id)
    : Exception($"Key not found in table {table}: [id:{(id is { } key ? key.ToString(CultureInfo.InvariantCulture) : "NULL")}]");

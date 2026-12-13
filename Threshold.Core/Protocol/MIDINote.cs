namespace Threshold.Core.Protocol;

public sealed class MIDINote : IEquatable<MIDINote>
{
    public static IReadOnlyList<string> Notes { get; } = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    public string Note { get; }
    public int Octave { get; }
    public int NoteNumber { get; }

    public MIDINote(string note, int octave)
    {
        ArgumentNullException.ThrowIfNull(note);

        Note = note;
        Octave = octave;
        NoteNumber = GetNoteNumber(note, octave) ?? 0;
    }

    public MIDINote(int noteNumber)
    {
        NoteNumber = noteNumber;
        Note = GetNote(noteNumber);
        Octave = GetOctave(noteNumber);
    }

    public static string GetNote(int noteNumber)
    {
        var index = noteNumber % 12;
        return index >= 0 && index < Notes.Count ? Notes[index] : "?";
    }

    public static int GetOctave(int noteNumber) => noteNumber / 12 - 1;

    public static int? GetNoteNumber(string note, int octave)
    {
        ArgumentNullException.ThrowIfNull(note);

        for (var i = 0; i < Notes.Count; i++)
        {
            if (Notes[i] == note)
            {
                return (octave + 1) * 12 + i;
            }
        }

        return null;
    }

    public bool Equals(MIDINote? other) => other is not null && Note == other.Note && Octave == other.Octave;

    public override bool Equals(object? obj) => obj is MIDINote other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Note, Octave);

    public override string ToString() => $"{Note}{Octave}";
}
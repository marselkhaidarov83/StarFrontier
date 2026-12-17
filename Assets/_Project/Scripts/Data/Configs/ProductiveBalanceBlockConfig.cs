using System;

public sealed class ProductiveBalanceBlockConfig : BaseConfig
{
    public int Block;
    public string SourceVersion;
    public string SourceHash;
    public BaseConfig RuntimeTarget;
    public Table[] Tables = Array.Empty<Table>();

    public enum TablePurpose { Model, Audit }
    public enum ValueKind { Empty, Number, Text }

    [Serializable]
    public sealed class Table
    {
        public string Name;
        public TablePurpose Purpose;
        public string[] Columns;
        public string[] KeyColumns;
        public Entry[] Rows;
    }

    [Serializable]
    public sealed class Entry
    {
        public string Key;
        public BaseConfig Target;
        public Value[] Values;
    }

    [Serializable]
    public struct Value
    {
        public ValueKind Kind;
        public string SourceText;
        public double Number;
    }
}

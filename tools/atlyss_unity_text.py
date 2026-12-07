"""Read Unity MonoBehaviour text with the stock extraction type-tree repair."""

from UnityPy.helpers import TypeTreeHelper
from UnityPy.streams import EndianBinaryReader, EndianBinaryWriter


def fixed_node(obj):
    node = obj._get_typetree_node()
    corrected = False
    for child in node.traverse():
        # The generator uses a scalar string type for a vector of strings.
        # A real scalar string has char elements rather than string elements.
        if child.m_Type != "string" or not child.m_Children:
            continue
        array = child.m_Children[0]
        if array.m_Type == "Array" and array.m_Children[1].m_Type == "string":
            child.m_Type = "vector"
            corrected = True
    return node, corrected


def read_mono(obj, node, corrected):
    if not corrected:
        return obj.read_typetree(nodes=node), False
    # The native reader still materializes these corrected nodes as scalar
    # strings. The Python reader honors the vector node and its alignment.
    raw = obj.get_raw_data()
    reader = EndianBinaryReader(raw, endian=obj.reader.endian)
    config = TypeTreeHelper.TypeTreeConfig(True, obj.assets_file, False)
    value = TypeTreeHelper.read_value(node, reader, config)
    if reader.Position != len(raw):
        raise ValueError(f"Read {reader.Position} of {len(raw)} serialized bytes")
    writer = EndianBinaryWriter(endian=obj.reader.endian)
    TypeTreeHelper.write_typetree(value, node, writer, assetsfile=obj.assets_file)
    if writer.bytes != raw:
        raise ValueError("No-op serialized round trip differs from source")
    return value, True

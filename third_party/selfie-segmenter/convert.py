"""Turns Google's selfie_segmenter.tflite into person-mask.bin, the file Scenes/Core/PersonModel.cs reads.

    python convert.py <selfie_segmenter.tflite> <person-mask.bin> [--until <tensor number>]

README.md says where the first file comes from. This needs nothing but Python. --until stops after the step that makes
that tensor, to compare the numbers in the middle with another program's.

What it writes, every number little-endian:
    "KSTM", then four 16-bit numbers: 1 for this layout, the layers, the buffers, the steps
    each layer, a block of numbers between two steps, in 16-bit numbers: height, width, channels, the buffer it lies in
    each step: one byte each for the kind, what follows it, the kernel's side and the stride, then the layers it reads, a and
        b, the layer it makes and a zero as 16-bit numbers, then where its weights and its bias start as 32-bit numbers
    the weights, as 16-bit floating point numbers
The first layer is the picture and the last step makes the mask. Layers that are never needed together share a buffer.
"""
import hashlib
import struct
import sys

SOURCE = "191ac9529ae506ee0beefa6b2c945a172dab9d07d1e802a290a4e4038226658b"
CONV, DEPTHWISE, AVERAGE, SCALE, ADD, TWICE, SPREAD = range(7)
NOTHING, RELU, HARD_SWISH, SIGMOID = range(4)
FOLLOWS = {19: RELU, 117: HARD_SWISH, 14: SIGMOID}  # TFLite's own numbers for these steps
NO_LAYER = 0xFFFF


class Tables:
    """The few parts of the FlatBuffers format that a TFLite file needs."""

    def __init__(self, data):
        self.data = data

    def one(self, kind, at):
        return struct.unpack_from("<" + kind, self.data, at)[0]

    def field(self, table, number):
        fields = table - self.one("i", table)
        if 4 + 2 * number >= self.one("H", fields):
            return 0
        offset = self.one("H", fields + 4 + 2 * number)
        return table + offset if offset else 0

    def number(self, table, number, kind, otherwise=0):
        at = self.field(table, number)
        return self.one(kind, at) if at else otherwise

    def target(self, table, number):
        at = self.field(table, number)
        return at + self.one("I", at) if at else 0

    def numbers(self, table, number, kind):
        at = self.target(table, number)
        return list(struct.unpack_from(f"<{self.one('I', at)}{kind}", self.data, at + 4)) if at else []

    def tables(self, table, number):
        at = self.target(table, number)
        return [at + 4 + 4 * i + self.one("I", at + 4 + 4 * i) for i in range(self.one("I", at))] if at else []


def convert(data, until):
    t = Tables(data)
    model = t.one("I", 0)
    codes = [max(t.number(c, 0, "b"), t.number(c, 3, "i")) for c in t.tables(model, 1)]
    graph, buffers = t.tables(model, 2)[0], t.tables(model, 4)
    tensors, outputs = t.tables(graph, 0), t.numbers(graph, 2, "i")
    shape = lambda tensor: t.numbers(tensors[tensor], 0, "i")
    operators = [(codes[t.number(o, 0, "I")], t.numbers(o, 1, "i"), t.numbers(o, 2, "i")[0], t.target(o, 4)) for o in t.tables(graph, 3)]

    halves = {}  # the weights: each is stored in 16 bits and has a step that makes 32 bits of it
    for code, reads, makes, _ in operators:
        if code == 6:
            at = t.target(buffers[t.number(tensors[reads[0]], 2, "I")], 0)
            halves[makes] = struct.unpack_from(f"<{t.one('I', at) // 2}e", data, at + 4)
    operators = [o for o in operators if o[0] != 6]
    readers = {}
    for _, reads, _, _ in operators:
        for tensor in reads:
            readers[tensor] = readers.get(tensor, 0) + 1

    # An activation that is the only one to read a step's result runs together with that step.
    joined = {reads[0]: (FOLLOWS[code], makes) for code, reads, makes, _ in operators if code in FOLLOWS and readers[reads[0]] == 1}
    operators = [o for o in operators if not (o[0] in FOLLOWS and o[1][0] in joined)]

    steps, weights = [], []

    def keep(values):
        start = len(weights)
        weights.extend(values)
        return start

    for code, reads, makes, options in operators:
        kernel = stride = start = bias = 0
        a, b = reads[0], None
        if code == 3:  # an ordinary convolution, whose weights are put in the order they are read: 16 outputs side by side
            kind, stride = CONV, t.number(options, 2, "i")
            to, kernel, wide, depth = shape(reads[1])
            assert kernel == wide and to % 8 == 0 and t.number(options, 3, "b") == 0
            assert kernel == 1 or (t.number(options, 0, "b") == 0 and stride == 2)
            w, inputs = halves[reads[1]], kernel * wide * depth
            start = keep(w[o * inputs + i] for first in range(0, to, 16) for i in range(inputs) for o in range(first, min(first + 16, to)))
            bias = keep(halves[reads[2]])
        elif code == 4:
            kind, stride, kernel = DEPTHWISE, t.number(options, 2, "i"), shape(reads[1])[1]
            assert t.number(options, 0, "b") == 0 and t.number(options, 3, "i") == 1 and t.number(options, 4, "b") == 0
            start, bias = keep(halves[reads[1]]), keep(halves[reads[2]])
        elif code == 1:
            kind = AVERAGE
            assert [t.number(options, 4, "i"), t.number(options, 3, "i")] == shape(a)[1:3] and shape(makes)[1:3] == [1, 1]
        elif code == 18:
            kind, b = SCALE, reads[1]
            assert shape(b)[1:3] == [1, 1]
        elif code == 0:
            kind, b = ADD, reads[1]
            assert shape(a) == shape(b)
        elif code == 23:
            kind = TWICE
            assert t.number(options, 3, "b") == 1 and [2 * side for side in shape(a)[1:3]] == shape(makes)[1:3]
        elif code == 32:  # MediaPipe's own: every point becomes a square of two by two, plus a bias
            kind, kernel, stride = SPREAD, 2, 2
            assert shape(reads[1])[:3] == [1, 2, 2] and shape(makes)[3] == 1
            start, bias = keep(halves[reads[1]]), keep(halves[reads[2]])
        else:
            raise SystemExit(f"This file has a step of kind {code}, which PersonModel.cs doesn't have.")
        follows = NOTHING
        if makes in joined and makes != until:
            follows, makes = joined[makes]
        steps.append([kind, follows, kernel, stride, a, b, makes, start, bias])
        if makes == until:
            break
    assert steps[-1][6] == (outputs[0] if until is None else until)

    # A buffer is free again after the last step that reads it.
    last_read = {}
    for number, step in enumerate(steps):
        for tensor in (step[4], step[5]):
            if tensor is not None:
                last_read[tensor] = number
    picture = steps[0][4]
    layers, where, free, count = [picture], {picture: 0}, [], 1
    for number, step in enumerate(steps):
        if free:
            where[step[6]] = free.pop()
        else:
            where[step[6]], count = count, count + 1
        layers.append(step[6])
        for tensor in {step[4], step[5]} - {None}:
            if last_read[tensor] == number:
                free.append(where[tensor])
    index = {tensor: number for number, tensor in enumerate(layers)}

    result = bytearray(b"KSTM" + struct.pack("<4H", 1, len(layers), count, len(steps)))
    for tensor in layers:
        result += struct.pack("<4H", *shape(tensor)[1:], where[tensor])
    for kind, follows, kernel, stride, a, b, makes, start, bias in steps:
        result += struct.pack("<4B4H2I", kind, follows, kernel, stride, index[a], NO_LAYER if b is None else index[b], index[makes], 0, start, bias)
    return bytes(result) + struct.pack(f"<{len(weights)}e", *weights), len(steps), len(weights)


def main():
    if len(sys.argv) not in (3, 5):
        raise SystemExit(__doc__)
    with open(sys.argv[1], "rb") as file:
        data = file.read()
    if hashlib.sha256(data).hexdigest() != SOURCE:
        raise SystemExit("This is not the file README.md names.")
    result, steps, weights = convert(data, int(sys.argv[4]) if len(sys.argv) == 5 else None)
    with open(sys.argv[2], "wb") as file:
        file.write(result)
    print(f"{steps} steps, {weights} weights, {len(result)} bytes, SHA-256 {hashlib.sha256(result).hexdigest()}")


main()

# 14. Hashes

### H1 (decided, §12) The hashes

`Sha256.Hash(b)`, `Md5.Hash(b)` and `Hmac.Sha256(key, message)` give the digest of the bytes of `b`, or of `message` under `key`, as `Bytes` in the order
their standards write it: 32 bytes of SHA-256 (FIPS 180-4), 16 of MD5 (RFC 1321) and 32 of HMAC-SHA256 (RFC 2104 over SHA-256, the tests of RFC 4231).
`Crc32.Hash(b)` gives the CRC-32/ISO-HDLC of the bytes, zlib's, as a `uint`, whose check value, of the bytes of `123456789`, is `0xCBF43926`. A key of
HMAC takes any length: a key longer than the block of 64 bytes is hashed first. A `string` is hashed through `s.Bytes`. The code of the four is Kurz in
the standard library (§12). They need no grant and build for every target, Windows among
them; their parameters are named `bytes`, `key` and `message`; and a block the system refuses for a digest or a state ends the process with
`allocation-failed`, as a list's does (M9). Every file sees the names `Sha256`, `Md5`, `Crc32`, `Hmac`, `Hex` and `FixedTime`, and a file's own
declaration of one, a type, a function, a variable or a parameter at any level, is `redeclared` (V9), while a field takes the name. *(assumed, §12: no
grant, every target, the `string` through `s.Bytes`, the names of the parameters, the refused block and the six names)*

Case: [hashing/sha256.kz](../corpus/hashing/sha256.kz)
```kurz
print(Hex.Encode(Sha256.Hash("abc".Bytes)))
print(Hex.Encode(Sha256.Hash(Bytes())))
print(Hex.Encode(Sha256.Hash("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq".Bytes)))
print(Hex.Encode(Sha256.Hash("abcdefghbcdefghicdefghijdefghijkefghijklfghijklmghijklmnhijklmnoijklmnopjklmnopqklmnopqrlmnopqrsmnopqrstnopqrstu".Bytes)))
mut million = Bytes()
while million.Count < 1000000 {
    million.Add(97)
}

Bytes digest = Sha256.Hash(million)
print(Hex.Encode(digest))
print(digest.Count)
```

Case: [hashing/md5.kz](../corpus/hashing/md5.kz)
```kurz
print(Hex.Encode(Md5.Hash("".Bytes)))
print(Hex.Encode(Md5.Hash("a".Bytes)))
print(Hex.Encode(Md5.Hash("abc".Bytes)))
print(Hex.Encode(Md5.Hash("message digest".Bytes)))
print(Hex.Encode(Md5.Hash("abcdefghijklmnopqrstuvwxyz".Bytes)))
print(Hex.Encode(Md5.Hash("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".Bytes)))
print(Hex.Encode(Md5.Hash("12345678901234567890123456789012345678901234567890123456789012345678901234567890".Bytes)))
print(Md5.Hash("a".Bytes).Count)
```

Case: [hashing/crc32.kz](../corpus/hashing/crc32.kz)
```kurz
print(Crc32.Hash("123456789".Bytes))
print(Crc32.Hash(Bytes()))
uint check = Crc32.Hash("The quick brown fox jumps over the lazy dog".Bytes)
print(check)
```

Case: [hashing/hmac.kz](../corpus/hashing/hmac.kz)
```kurz
// the bytes `value` repeated `count` times
Bytes Repeated(byte value, int count) {
    mut b = Bytes()
    while b.Count < count {
        b.Add(value)
    }

    return b
}

print(Hex.Encode(Hmac.Sha256(Repeated(11, 20), "Hi There".Bytes)))
print(Hex.Encode(Hmac.Sha256("Jefe".Bytes, "what do ya want for nothing?".Bytes)))
print(Hex.Encode(Hmac.Sha256(Repeated(170, 20), Repeated(221, 50))))
mut key = Bytes()
while key.Count < 25 {
    key.Add(byte(key.Count + 1))
}

print(Hex.Encode(Hmac.Sha256(key, Repeated(205, 50))))
print(Hex.Encode(Hmac.Sha256(Repeated(12, 20), "Test With Truncation".Bytes)[0..<16]))
print(Hex.Encode(Hmac.Sha256(Repeated(170, 131), "Test Using Larger Than Block-Size Key - Hash Key First".Bytes)))
print(Hex.Encode(Hmac.Sha256(Repeated(170, 131), "This is a test using a larger than block-size key and a larger than block-size data. The key needs to be hashed before being used by the HMAC algorithm.".Bytes)))
```

Case: [hashing/name-redeclared.kz](../corpus/hashing/name-redeclared.kz)
```kurz
// the hexadecimal digits of a number, under a name every file sees
data Hex(int Digits)

print(1)
```

### H2 (decided, §12) `Hex.Encode`

`Hex.Encode(b)` gives the hexadecimal of the bytes of `b` as a `string`: two digits for each byte, the higher
half first, in lower case, as Rust's `hex::encode`; the bytes of an empty list give the empty string. `print`
of a `Bytes` stays the list of its numbers (A6) (§12).

Case: [hashing/hex.kz](../corpus/hashing/hex.kz)
```kurz
Bytes b = [0, 1, 15, 16, 171, 255]
print(Hex.Encode(b))
print(Hex.Encode(Bytes()) == "")
print(b)
```

Case: [hashing/sha256.kz](../corpus/hashing/sha256.kz)

Case: [hashing/md5.kz](../corpus/hashing/md5.kz)

Case: [hashing/hmac.kz](../corpus/hashing/hmac.kz)

### H3 (decided, §12) A hasher takes a message in pieces

`Sha256.New()`, `Md5.New()` and `Crc32.New()` make a hasher of the type `Sha256`, `Md5` or `Crc32`, and
`Hmac.NewSha256(key)` one of the type `Hmac` under the key. `h.Update(b)` adds the bytes of `b` to the
message, and `h.Finish()` gives the digest of the message, as the hash of H1 gives it, a `uint` for a
`Crc32` and `Bytes` for the others, and starts the hasher over, a hasher of `Hmac` under its key, so that
a `Finish` with no `Update` before it gives the digest of no bytes (§12). `Update` and `Finish` change
the hasher, so that their receiver is one a list's `Add` takes, a value reachable through a `mut`
variable (M5); another receiver is `mut-required`. *(assumed, §12: `Hmac.NewSha256` and the type `Hmac`;
the `mut` receiver)*

Case: [hashing/pieces.kz](../corpus/hashing/pieces.kz)
```kurz
Bytes message = "The quick brown fox jumps over the lazy dog".Bytes
mut h = Sha256.New()
h.Update(message[0..<10])
h.Update(Bytes())
h.Update(message[10..<message.Count])
print(Hex.Encode(h.Finish()))
print(Hex.Encode(Sha256.Hash(message)))
print(Hex.Encode(h.Finish()))
mut c = Crc32.New()
c.Update(message[0..<3])
c.Update(message[3..<message.Count])
print(c.Finish())
print(c.Finish())
mut m = Hmac.NewSha256("key".Bytes)
m.Update(message[0..<20])
m.Update(message[20..<message.Count])
print(Hex.Encode(m.Finish()))
m.Update(message)
print(Hex.Encode(m.Finish()))
mut d = Md5.New()
d.Update(message)
print(Hex.Encode(d.Finish()))
```

Case: [hashing/update-without-mut.kz](../corpus/hashing/update-without-mut.kz)
```kurz
h = Sha256.New()
h.Update("abc".Bytes)
print(h)
```

### H4 (decided, §12) A tag is checked in fixed time

`Hmac.VerifySha256(key, message, tag)` is a `bool`: whether `tag` is the tag of H1 of the message under the key. `FixedTime.Equal(a, b)` is a
`bool`: whether two `Bytes`, each plain or a `Secret<Bytes>` (H8), hold the same bytes. Bytes of another count give `false`; else the Kurz
code of both reads every byte and stops at no difference, which promises nothing of the code the backend makes of it (§12). *(assumed, §12:
the two names and the words of the promise)*

Case: [hashing/verify.kz](../corpus/hashing/verify.kz)
```kurz
Bytes key = "key".Bytes
Bytes message = "The quick brown fox jumps over the lazy dog".Bytes
Bytes tag = Hmac.Sha256(key, message)
print(Hmac.VerifySha256(key, message, tag))
print(Hmac.VerifySha256(key, "The quick brown fox jumps over the lazy cat".Bytes, tag))
print(Hmac.VerifySha256(key, message, tag[0..<16]))
print(FixedTime.Equal(tag, Hmac.Sha256(key, message)))
print(FixedTime.Equal("abc".Bytes, "abd".Bytes))
print(FixedTime.Equal(Bytes(), Bytes()))
```

### H5 (decided, §12) The lint `md5-insecure`

Every call of a function of `Md5`, `Md5.Hash` and `Md5.New`, is the lint `md5-insecure`: a warning at the call, in every kind of build, where no mark
silences the call's line (E5), which builds the program, written as the command writes an error, with `warning:` before the id, `app.kz:3: warning:
md5-insecure: <text>` (§12). A line in `project.kz` silences the lint for its package; the form of that line stands open (§14): a table of lint ids with a
level, as Cargo's `[lints]`, or a list of the ids it silences; while it stands open, no line silences the lint for a package, and a mark at the site, `allow
md5-insecure`, silences it in one statement or one block (E5). With `--warnings-as-errors` the lint fails the build as an error does (E8). *(assumed, §12:
the id, the form of the warning, and that the calls are those of `Md5`'s functions, which a hasher's `Update` and `Finish` are not)* A call the text writes
once is the lint once, in however many copies the build reads it: the two runs of a `retry` (J14), a block that a keyword's template holds twice (J4), the
passes of a loop over `T.Fields` and the copies of a generic function (T33), while a call that a template writes itself is the lint of each use, and of
`cache-copies`, `md5-insecure` and `move-copies` once more at the declaration, whatever parts a use may leave out (J2). The lints `cache-copies` (J16),
`move-copies` (U47) and `vouch-unneeded` (U59) count so too *(assumed, §12)*.

No case: a warning changes neither what a program prints nor whether it compiles, and a corpus header
cannot expect one (V12).

### H6 (assumed, §12) A hasher is a value

A hasher is a value: a copy goes on from where the hasher stood, as a list's copy does (M3), and a change
of one leaves the other as it was. The text of a hasher is the name of its type and nothing of its state,
`Sha256`. `==` on two hashers is `type-mismatch`, as on two files, and so is `==` on a `data` value
that holds one, as on one that holds a file (D3). *(assumed, §12)*

Case: [hashing/hasher-copy.kz](../corpus/hashing/hasher-copy.kz)
```kurz
mut h = Sha256.New()
h.Update("ab".Bytes)
mut other = h
h.Update("c".Bytes)
other.Update("d".Bytes)
print(Hex.Encode(h.Finish()))
print(Hex.Encode(other.Finish()))
print(h)
c = Crc32.New()
m = Hmac.NewSha256("key".Bytes)
print("{c} {m}")
print([Crc32.New()])
```

Case: [hashing/hasher-equal.kz](../corpus/hashing/hasher-equal.kz)
```kurz
a = Sha256.New()
b = Sha256.New()
print(a == b)
```

### H7 (decided, §12) `Hex.Decode`

`Hex.Decode(s)` reads the hexadecimal digits of a string back into its bytes and gives `Bytes | HexError` (O1). `data HexError(HexKind Kind, int At)` with `enum
HexKind { OddLength, InvalidDigit }` holds none of the input: `At` is the position of the first character that is not a digit, counted in bytes (X2), and the text
of the error is the words of its kind in lower case and its position, `invalid digit at 3` (§12). The digits are read in upper and lower case, with no `0x` and no
whitespace, as the `hex` crate's `decode`; a string of an odd length is `OddLength`, with `At` its length, the length being read before the digits, so that `"0xf"`
is `odd length at 3`; and `HexError` and `HexKind` are types every file sees, as `ParseError` is (X7), so that a file's own declaration of one is `redeclared` (V9)
*(assumed, §12: the digits read and the two names, defaults of the question; the odd length)*.

Case: [hashing/hex-decode.kz](../corpus/hashing/hex-decode.kz)
```kurz
void Show(string s) {
    match Hex.Decode(s) {
        Bytes b => print(b)
        HexError e => print(e)
    }
}

Show("0001abFF")
Show("abc")
Show("0xff")
// an odd length and a character that is no digit: the length is read first
Show("0xf")
Show("")
// a letter of two bytes is an even length, and its first byte is no digit
Show("ä")
```

Case: [hashing/hex-kind-redeclared.kz](../corpus/hashing/hex-kind-redeclared.kz)
```kurz
enum HexKind { Lost }

print(1)
```

### H8 (decided, §12) `Secret<T>`

A value of the type `Secret<T>` is one the checker refuses in the condition of a branch, in an index, in a
division and in any other operation whose time depends on its operands, and the emitter emits it behind
barriers to the optimizer, so that the code that holds it, a cipher primitive of the standard library or a
program's own code, keeps its time independent of its secret data, as Jasmin, CT-Wasm and FaCT do (§12).
LLVM's own backend is still read by a timing test on each target, which is the cost (§12) *(assumed,
§12: a test of the dudect kind)*.

A value enters through `Secret(x)`, as CT-Wasm's `classify` does, and `x` itself stays plain. It leaves
through `s.Declassify()`, in a program's code as in `std/`, which gives the plain value back, as CT-Wasm's
`declassify` and Jasmin's `#declassify` do (§12, against functions of `std/` alone giving results that are
not secret and no declassify in a program). A field of a program's settings marked `secret` holds a
`Secret<T>`, read through `Declassify()` at each use (B1) (§12). *(assumed, §12: `Secret(x)`)*

What a program can do with one:

- `key.Count` of a secret `Bytes` is a plain `int`, and an item and a part, `key[0]` and `key[0..<16]`, at plain
  places, are secret again (§12). *(assumed, §12: the same of every other secret list)* A loop `for b in key` gives
  each item as a secret, and `key?[0]` of a nullable one gives a secret or `null`. An assignment `key[0] = x` to an
  item takes a secret of the item's type, as a variable of that type does, `Secret(...)` around a plain value.
  *(assumed, §12: the loop, `?[` and the assignment)*
- `+%`, `-%`, `*%`, `&`, `|`, `^`, `~`, `<<` and `>>` by a plain count, `<`, `<=`, `>`, `>=`, `==` and `!=`
  of integers, of which one or both are secret, give a secret of the type that the operator gives for the
  plain values, so that `a < b` of two `Secret<int>` is a `Secret<bool>`. *(assumed, §12)*
- `ulong.MultiplyHigh(a, b)` and `long.MultiplyHigh(a, b)` (T42), of which one or both are secret, give a secret, so
  that arithmetic on long numbers can be written over secrets, a carry being the comparison `(a +% b) < a`. The
  call is one multiplication, `mul` for a `ulong` and `imul` for a `long` on x86-64, `umulh` and `smulh` on 64-bit Arm.
  They stand on the lists Intel and Arm publish of the instructions whose time does not follow their data where the
  processor runs in a mode for that, DOITM and DIT. Kurz does not switch it on, for this call as for every other
  operation on a secret, so what the call holds is that no branch and no address follows a value. *(assumed, §4)*
- `Secret.Select(condition, a, b)`, of a `Secret<bool>` and of two secrets of one type, two integers or two `bool`s,
  gives a secret of that type, `a` where the condition is true, else `b`, and reads both. A plain value enters through
  `Secret(...)` here as everywhere: a plain condition, and a plain value beside a secret, are `type-mismatch`, and two
  plain values, and secrets of two types, are `cannot-infer` (T27). *(assumed, §12)*
- `Hmac`, `AesGcm` and `XAesGcm` (H1, H2, H9, H10) take a key that is `Bytes` or `Secret<Bytes>`, and what they
  give is plain; `FixedTime.Equal` (H4) takes secrets
  too and gives a plain `bool` (§12); and `Hex.Decode` (H7) of a
  `Secret<string>` gives `Secret<Bytes> | HexError`, whose position is plain. *(assumed, §12: `Hex.Decode`)*

- An integer type of a secret integer, `uint(b)`, `byte(word >> 24)`, gives a secret of that type where every value
  fits: where the type holds every value of the secret's, or where the secret is `s & c`, `c` a constant of zero or more that the type
  holds, or `s >> n` of a type without a sign, `n` a constant that leaves no more bits than the largest value of the type has, 31 for an
  `int` and 32 for a `uint`. Any other conversion, `short(s & -1)` and `int(u >> 32)` of a `ulong` among them, is
  `secret-timing`, since a test build looks whether the value fits, and branches (T20). `s << n | s >> m` of one `uint` or
  `ulong`, `n` and `m` constants that make up its width, is one operation, a rotation. *(assumed, §12)*
- `Secret<Vector64<T>>`, `Secret<Vector128<T>>` and `Secret<Vector256<T>>` (R18) are types as `Secret<int>` is, and an instruction whose time does not follow its values takes one, or a plain vector beside one, and gives a secret (§12) *(assumed:
  `Secret<Vector64<T>>` among them)*. These are the ones on the lists Intel and Arm publish of their instructions with data-independent timing, by the names of R18: of `X86.Aes`, `X86.Pclmulqdq` and `X86.Sha` all; of `X86.Sse2` `Add`, `And`, `Xor`,
  `CompareEqual`, `Shuffle`, `MoveMask`, `ShiftLeftLogical128BitLane`, `ShiftRightLogical128BitLane`, `LoadVector128` and `Store`; of `X86.Ssse3` `Shuffle` and `AlignRight`; of `X86.Sse41` `Blend` and `Extract`; of `Arm.AdvSimd` `Add`, `AddPairwise`,
  `And`, `Or`, `Xor`, `CompareEqual`, `MaxPairwise`, `ExtractVector64`, `ExtractVector128`, `ReverseElement8`, `MultiplyWideningLower`, `MultiplyWideningUpper`, `ZeroExtendWideningLower`, `ZeroExtendWideningUpper`, `ExtractNarrowingLower`,
  `ExtractNarrowingUpper`, `LoadVector64`, `LoadVector128` and `Store`; of `Arm.Aes` `Encrypt`, `Decrypt`, `MixColumns`, `InverseMixColumns`, `PolynomialMultiplyWideningLower` and `PolynomialMultiplyWideningUpper`; of `Arm.Sha1` all; of `Arm.Sha256`
  `HashUpdate1`, `HashUpdate2`, `ScheduleUpdate0` and `ScheduleUpdate1`; of `Arm.Crc32` `ComputeCrc32` and `ComputeCrc32C`; and the operations on lanes, `Create`, `GetElement`, `GetLower`, `GetUpper`, `ToVector128` and those that read a vector's bits
  as other lanes, `AsByte` among them. Intel and Arm promise it for a mode of the processor, `DOITM` and `DIT`, which no program of Kurz switches on. A sum of `float`s or `double`s with a secret is `secret-timing`, as is any other intrinsic, and so
  is a secret as the index of a lane or as a constant that an instruction holds, the lane of `Extract` among those. *(assumed, §12: the list, its functions under `Arm`, the mode, and the plain vector beside a secret one)*
- In a `raw` block `Secret<T>*` is a pointer to secrets: a read through it gives a `Secret<T>` and a write takes one, and the `Pointer` of a secret list or string is one (§12). `Ptr<U>(p)` of it, or of a pointer to values that
  hold one, where `U` is no secret and another type than the pointer's own, and an instruction that stores a secret at a plain address, are `type-mismatch`, and a secret as the offset of a pointer is `secret-timing`. `long(p)`
  is a plain number, so where a pointer made of a number leads is the business of `raw`, as it is for every pointer (R14). *(assumed, §12: `s.Pointer`, `Ptr<U>` and `long(p)`)*

Every other use is refused, with the error id `secret-timing` where the time would follow the value: the
condition of an `if`, a `while` or a `?:`, an end of a range, the bound of a `for` among them, the subject of a `match`, an operand
of `&&`, `||` and `!`, an index, `/` and `%`, the count of a shift, `==` of two secret `string`s or
`Bytes`, which stops at the first byte that differs, `+`, `-` and `*`, and a `-` before one value, which look for an
overflow in a test build and branch where one is (T12), every operator on a secret `bool`, `a ^ b`, `a == b` and `~a`
of two among them, since the operators take integers alone, and an operator on a `double` or a `float`, whose time
follows its value on some processors. An operator with a secret on one side and a nullable value on the other is
`nullable-unchecked`, whichever side the nullable value is on (N2), but for `==` and `!=`, which are `type-mismatch`
there. A secret where a value of its plain type is required, a key of a map among them, `==` of two values
that hold a secret, and a type that is or holds one as the key of a map, are `type-mismatch`. *(assumed, §12: the
lists, the ids and the nullable side)*

A text asked of a secret itself, by `print`, a hole of a string, a log call or `string.Join`, is `secret-logged`; a value
that holds a secret is written with `[secret]` in its place; and JSON refuses both at compile time.
So `T.Fields` and `T.Make` (T33) of a `data` type that holds one, in a field, a
list, a `?` or deeper, are `secret-logged`, whatever the code does with the field, and so are `T.Cases` of a union and
`T.Item`, `T.Key`, `T.Value` and `T.Inner` of a type that holds one; and a secret meets no limit of an
interface whose only member is `string Text()` (T19), which is `type-mismatch`. *(assumed, §12: the id, that of the
log's rule, and the sentence on `T.Fields`, `T.Make`, `T.Cases`, the parts and the limit)*

A secret has no other member and no other method (`unknown-name`), `Secret` no other function (`unknown-name`), and
`s.Declassify` without its call is `syntax`. Every file sees `Secret`, and a file's own declaration of it is
`redeclared` (V9). The memory of a secret is not cleared. *(assumed, §12: this paragraph)*

The library's own code is held to this rule: `AesGcm`, `XAesGcm` and `Hmac` are written over `Secret<T>`, a plain key too, and the checker
reads them as it reads a program (§12). `FixedTime.Equal` and `Hex.Decode` of a secret are too. They let go of the encrypted bytes and their
tag, of whether a tag is right, of the text of one that is, of the tag of a message, of whether two lists are the same, and of the place of a
digit that is none. The block of a list or of a hasher that they make has a plain address, as every list's has, and they read a secret there
through a pointer to secrets. *(assumed, §12: these two functions, what is let go, and the plain address)*

Case: [hashing/secret.kz](../corpus/hashing/secret.kz)
```kurz
s = Secret(5)
print(s.Declassify())

// the length is plain, and an item or a part is a secret again
key = Secret("abcdef".Bytes)
print("{key.Count} {key[1].Declassify()}")
print(key[1..<3].Declassify())

// an operator the checker takes gives a secret
mut Secret<int> differs = Secret(0)
for i in 0..<key.Count {
    differs = differs | (key[i] ^ key[i])
}

print((differs == 0).Declassify())
a = Secret(0xF0F0F0F0U)
print((a ^ 5U +% 2U).Declassify())
print((~a).Declassify())

// a choice without a branch
less = a < 5U
print(Secret.Select(less, a, Secret(3U)).Declassify())
print(Secret.Select(less, Secret(false), Secret(true)).Declassify())
```

Case: [hashing/secret-multiply-high.kz](../corpus/hashing/secret-multiply-high.kz)
```kurz
// one secret side makes the upper half a secret, as it makes that of `*%`
s = Secret(ulong.MaxValue)
Secret<ulong> high = ulong.MultiplyHigh(s, s)
print("{high.Declassify()} {(s *% s).Declassify()}")
print("{ulong.MultiplyHigh(s, 3).Declassify()} {ulong.MultiplyHigh(3, s).Declassify()}")
print(long.MultiplyHigh(Secret(-5), Secret(long.MaxValue)).Declassify())
print((ulong.MultiplyHigh(Secret(7U), s) == 6).Declassify())
```

Case: [hashing/secret-key.kz](../corpus/hashing/secret-key.kz)
```kurz
plain = Sha256.Hash("a key".Bytes)
key = Secret(plain)
print(FixedTime.Equal(key, plain))
print(FixedTime.Equal(key, Secret(Sha256.Hash("no key".Bytes))))

// a call with a key takes it plain or secret, and what it gives is plain
message = "the text".Bytes
print(Hmac.Sha256(key, message) == Hmac.Sha256(plain, message))
print(Hmac.VerifySha256(key, message, Hmac.Sha256(plain, message)))
nonce = "twenty-four bytes of it.".Bytes
print(AesGcm.Encrypt(key, nonce[0..<12], message, Bytes()) == AesGcm.Encrypt(plain, nonce[0..<12], message, Bytes()))
match XAesGcm.Decrypt(key, nonce, XAesGcm.Encrypt(key, nonce, message, Bytes()), Bytes()) {
    Bytes b => print(string.FromUtf8Lossy(b))
    Tampered => print("tampered")
}

// the digits of a secret give a secret
void Read(Secret<string> digits, Bytes same) {
    match Hex.Decode(digits) {
        Secret<Bytes> b => print(FixedTime.Equal(b, same))
        HexError e => print(e)
    }
}

Read(Secret(Hex.Encode(plain)), plain)
Read(Secret("000g"), plain)
```

Case: [hashing/secret-in-a-value.kz](../corpus/hashing/secret-in-a-value.kz)
```kurz
data Login(string User, Secret<string> Password)

login = Login("ann", Secret("hunter2"))
print(login)
print("{[login.Password, Secret("another")]} of {login.User}")
```

Case: [hashing/secret-condition.kz](../corpus/hashing/secret-condition.kz)
```kurz
key = Secret("a key".Bytes)
differs = key[0] ^ 97
if differs == 0 {
    print("a key that starts with an a")
}
```

Case: [hashing/secret-index.kz](../corpus/hashing/secret-index.kz)
```kurz
table = [3, 1, 4, 1, 5]
s = Secret(2)
print(table[s])
```

Case: [hashing/secret-division.kz](../corpus/hashing/secret-division.kz)
```kurz
s = Secret(17)
print((s % 5).Declassify())
```

Case: [hashing/secret-plus.kz](../corpus/hashing/secret-plus.kz)
```kurz
// a test build looks for an overflow, and `+%` does not
s = Secret(17)
print((s + 5).Declassify())
```

Case: [hashing/secret-minus.kz](../corpus/hashing/secret-minus.kz)
```kurz
// the smallest `int` has no opposite, so that a test build looks for an overflow
balance = Secret(5)
print((-balance).Declassify())
```

Case: [hashing/secret-bools.kz](../corpus/hashing/secret-bools.kz)
```kurz
read = Secret(true)
written = Secret(false)
print((read ^ written).Declassify())
```

Case: [hashing/secret-nullable-operand.kz](../corpus/hashing/secret-nullable-operand.kz)
```kurz
int? Given(bool some) => some ? 3 : null

hidden = Secret(4)
n = Given(true)
// an operator that takes a secret and a plain value asks for the check of the nullable one, on either side
print((hidden +% n).Declassify())
```

Case: [hashing/secret-select-plain.kz](../corpus/hashing/secret-select-plain.kz)
```kurz
balance = Secret(5)
print(Secret.Select(balance < 9, balance, Secret(0)).Declassify())
// a plain value enters through `Secret(...)`, here too
print(Secret.Select(balance < 9, balance, 0).Declassify())
```

Case: [hashing/secret-equal.kz](../corpus/hashing/secret-equal.kz)
```kurz
key = Secret("a key".Bytes)
other = Secret("a kez".Bytes)
print(key == other)
```

Case: [hashing/secret-as-a-key.kz](../corpus/hashing/secret-as-a-key.kz)
```kurz
ages = Map<Secret<string>, int>()
print(ages.Count)
```

Case: [hashing/secret-printed.kz](../corpus/hashing/secret-printed.kz)
```kurz
key = Secret("a key".Bytes)
print(key)
```

Case: [hashing/secret-in-a-hole.kz](../corpus/hashing/secret-in-a-hole.kz)
```kurz
key = Secret("a key")
print("the key is {key}")
```

Case: [hashing/secret-walked.kz](../corpus/hashing/secret-walked.kz)
```kurz
data Login(string User, Secret<string> Password)

// the fields of a value as text, as a library that writes JSON walks them
string Written<T>(T value) {
    mut text = ""
    for f in T.Fields {
        text = "{text}{f.Name}={One(f.Get(value))};"
    }

    return text
}

string One<T>(T value) => match T.Kind {
    TypeKind.Data => Written(value)
    else => "..."
}

print(Written(Login("ann", Secret("hunter2"))))
```

Case: [hashing/secret-member.kz](../corpus/hashing/secret-member.kz)
```kurz
// no name reads the value, after `?.` neither: `Declassify()` gives it
Secret<int>? pin = Secret(4711)
print(pin?.Value)
```

Case: [hashing/secret-no-call.kz](../corpus/hashing/secret-no-call.kz)
```kurz
pin = Secret(4711)
print(pin.Declassify)
```

Case: [hashing/secret-instructions.kz](../corpus/hashing/secret-instructions.kz)
```kurz
void Mix() {
    // a vector that is a secret, whose lanes and whose results are secrets again
    key = Secret(Vector128.Create(3UL, 5UL))
    if X86.Sse2.IsSupported {
        sum = X86.Sse2.Add(key, Vector128.Create(4UL))
        print(sum.GetElement(1).Declassify())
        raw {
            // a pointer to secrets: what is read through it is one, and an instruction stores to it
            byte* room = List<byte>.Allocate(16L)
            Secret<byte>* p = Ptr<Secret<byte>>(room)
            X86.Sse2.Store(p, X86.Sse2.Xor(key, Vector128.Create(1UL)).AsByte())
            p[1] = p[0]
            print((p[0] ^ p[8]).Declassify())
            print(List<byte>.FromRaw(room, 16L)[0..<2])
        }
    } else {
        // the same on a processor without these instructions, by numbers that are secrets
        print((key.GetElement(1) +% 4UL).Declassify())
        low = key.GetElement(0) ^ 1UL
        print((low ^ key.GetElement(1) ^ 1UL).Declassify())
        first = byte(low & 0xFFUL).Declassify()
        print([first, first])
    }
}

Mix()
```

Case: [hashing/secret-converted.kz](../corpus/hashing/secret-converted.kz)
```kurz
// a conversion that nothing has to look at: the type is wider, or `>>` and `&` leave few enough bits
word = Secret(0xA1B2C3D4U)
print(ulong(word).Declassify())
print(byte(word >> 24).Declassify())
print(byte(word & 0xFFU).Declassify())
print((word << 8 | word >> 24).Declassify() == 0xB2C3D4A1U)
```

Case: [hashing/secret-converted-looked-at.kz](../corpus/hashing/secret-converted-looked-at.kz)
```kurz
// a test build looks whether 212 fits a byte, and branches
word = Secret(212U)
print(byte(word).Declassify())
```

Case: [hashing/secret-instruction-timing.kz](../corpus/hashing/secret-instruction-timing.kz)
```kurz
void Go() {
    raw {
        // the time of a sum of two `double`s follows them on some processors
        print(X86.Sse2.Add(Secret(Vector128.Create(1.5)), Vector128.Create(2.5)).GetElement(0).Declassify())
    }
}

Go()
```

Case: [hashing/secret-stored-plain.kz](../corpus/hashing/secret-stored-plain.kz)
```kurz
void Go() {
    raw {
        byte* room = List<byte>.Allocate(16L)
        X86.Sse2.Store(room, Secret(Vector128.Create(byte(7))))
        print(List<byte>.FromRaw(room, 16L).Count)
    }
}

Go()
```

Case: [hashing/secret-pointer-copied.kz](../corpus/hashing/secret-pointer-copied.kz)
```kurz
class Box(mut Secret<byte> Held)
data Keys(Secret<byte> Low, Secret<byte> High)

void Copies() {
    raw {
        byte* room = List<byte>.Allocate(8L)
        for i in 0..<8 {
            room[i] = byte(i + 7)
        }

        // a secret copied through a pointer into a field, into a variable by its address, and from one address to another
        Secret<byte>* p = Ptr<Secret<byte>>(room)
        box = Box(p[7])
        box.Held = *p
        print(box.Held.Declassify())
        mut Secret<byte> x = p[7]
        Secret<byte>* at = &x
        *at = p[1]
        print(x.Declassify())
        p[7] = p[2]
        print(p[7].Declassify())

        // a pointer to values that hold secrets, of its own type again, reads them as secrets
        Keys* keys = Ptr<Keys>(room)
        print(Ptr<Keys>(keys)[1].High.Declassify())
        print(keys[2].Low.Declassify())
        print(List<byte>.FromRaw(room, 8L).Count)
    }
}

Copies()
```

Case: [hashing/secret-pointer-plain.kz](../corpus/hashing/secret-pointer-plain.kz)
```kurz
void Go() {
    key = Secret("abc".Bytes)
    raw {
        Secret<byte>* p = key.Pointer
        print(Ptr<byte>(p)[0])
    }
}

Go()
```

Case: [hashing/secret-redeclared.kz](../corpus/hashing/secret-redeclared.kz)
```kurz
data Secret(int At)

print(1)
```

### H9 (decided, §12) `AesGcm`

`AesGcm.Encrypt(key, nonce, plain, associated)` gives the bytes of `plain` encrypted by AES-256-GCM (FIPS
197, NIST SP 800-38D) and the 16 bytes of the tag behind them, and `AesGcm.Decrypt(key, nonce, encrypted,
associated)` gives the text back, a `Bytes | Tampered`: the case `Tampered` where the encrypted bytes, the
tag, `associated`, the nonce or the key is another than at `Encrypt`, which the cipher does not tell apart,
or where there are fewer bytes than a tag has (O1). `associated` is not encrypted and is no part of the
result; it is what the text belongs to, the name of an order among others, and is always written, `Bytes()`
where there is nothing (§12). Every program can call both, with no grant (§12).

The key has 32 bytes and the nonce 12. A call with a key or a nonce of another length ends as a `throw` does (O6),
with the text `a key of 16 bytes, and AES-256-GCM takes 32` or `a nonce of 24 bytes, and AES-256-GCM takes 12`, since
it is a mistake in the program (§12). The key is looked at first, then the nonce, then, in `Decrypt`, whether there
are fewer bytes than a tag has. *(assumed, §12: that order)*

No two texts under one key take the same nonce: whoever has both results learns how the two texts differ and
can make a tag that `Decrypt` takes, and nothing notices it. The nonce is no secret, and a program keeps it
beside the result. One that draws its nonces at random does so for at most 2 to the 32nd texts under one key
(NIST SP 800-38D, 8.3), so a program takes `XAesGcm` (H10) unless the other side prescribes 12 bytes, as TLS
does (§12).

The two names and `Tampered` are names every file sees, so that a file's own declaration of one is
`redeclared` (V9). The key is `Bytes` or `Secret<Bytes>`, as that of `Hmac` is (H8); nothing keeps the round keys of a key between two
calls; a result the system refuses the room for ends the process with `allocation-failed` (M9); and no speed is
promised. Where the CPU, an x86-64 or a 64-bit Arm one, has the instructions for AES and for the carry-less multiplication, the code takes
them; elsewhere it computes with numbers. Either way it reads no table and takes no branch by the key or the text.
The checker sees that of all the code holds as a `Secret<T>`; the blocks that the library makes have a plain address besides, and it does
not see a plain read there (H8). *(assumed, §12: this paragraph, the names of the parameters, and that fewer bytes than a tag has are `Tampered`)*

Case: [hashing/aes-gcm.kz](../corpus/hashing/aes-gcm.kz)
```kurz
Bytes Hexed(string digits) => Hex.Decode(digits) else { HexError e => throw "{e}" }

// a vector of NIST's gcmEncryptExtIV256.rsp: 51 bytes of text and 20 beside it
key = Hexed("24501ad384e473963d476edcfe08205237acfd49b5b8f33857f8114e863fec7f")
nonce = Hexed("9ff18563b978ec281b3f2794")
associated = Hexed("adb5ec720ccf9898500028bf34afccbcaca126ef")
plain = Hexed("27f348f9cdc0c5bd5e66b1ccb63ad920ff2219d14e8d631b3872265cf117ee86757accb158bd9abb3868fdc0d0b074b5f01b2c")
encrypted = AesGcm.Encrypt(key, nonce, plain, associated)
print(Hex.Encode(encrypted))
match AesGcm.Decrypt(key, nonce, encrypted, associated) {
    Bytes b => print(Hex.Encode(b))
    Tampered => print("tampered")
}

// no text and nothing beside it, under a key and a nonce of zeros: the tag alone
mut zeros = Bytes()
while zeros.Count < 32 {
    zeros.Add(0)
}

tag = AesGcm.Encrypt(zeros, zeros[0..<12], Bytes(), Bytes())
print(Hex.Encode(tag))
match AesGcm.Decrypt(zeros, zeros[0..<12], tag, Bytes()) {
    Bytes b => print(b.Count)
    Tampered => print("tampered")
}
```

Case: [hashing/aes-gcm-tampered.kz](../corpus/hashing/aes-gcm-tampered.kz)
```kurz
key = Sha256.Hash("a key".Bytes)
nonce = "twenty-four bytes of it.".Bytes

void Show(Bytes | Tampered opened) {
    match opened {
        Bytes b => print(string.FromUtf8Lossy(b))
        Tampered => print("tampered")
    }
}

order = "orders/17".Bytes
encrypted = XAesGcm.Encrypt(key, nonce, "pay 100 euros".Bytes, order)
Show(XAesGcm.Decrypt(key, nonce, encrypted, order))
// a byte of the text, a byte of the tag, the last byte cut off, another order, another key, and fewer bytes than a tag
mut text = encrypted
text[4] = byte(int(text[4]) ^ 1)
Show(XAesGcm.Decrypt(key, nonce, text, order))
mut tag = encrypted
tag[tag.Count - 1] = byte(int(tag[tag.Count - 1]) ^ 128)
Show(XAesGcm.Decrypt(key, nonce, tag, order))
Show(XAesGcm.Decrypt(key, nonce, encrypted[0..<encrypted.Count - 1], order))
Show(XAesGcm.Decrypt(key, nonce, encrypted, "orders/18".Bytes))
Show(XAesGcm.Decrypt(Sha256.Hash("no key".Bytes), nonce, encrypted, order))
Show(AesGcm.Decrypt(key, nonce[0..<12], Bytes(), order))
```

Case: [hashing/aes-gcm-lengths.kz](../corpus/hashing/aes-gcm-lengths.kz)
```kurz
string Shown(Bytes | Tampered given) => match given {
    Bytes b => "{b.Count} bytes"
    Tampered => "tampered"
}

// what a call gives, or the text it ends with
string Encrypted(Bytes key, Bytes nonce) {
    return attempt { Shown(AesGcm.Encrypt(key, nonce, "a text".Bytes, Bytes())) } else {
        Crashed c => "{c.Reason}"
    }
}

// three bytes are fewer than a tag has
string Decrypted(Bytes key, Bytes nonce) {
    return attempt { Shown(AesGcm.Decrypt(key, nonce, "abc".Bytes, Bytes())) } else {
        Crashed c => "{c.Reason}"
    }
}

right = Sha256.Hash("a key".Bytes)
twelve = "twelve bytes".Bytes
longer = "twenty-four bytes of it.".Bytes
print(Encrypted(right, twelve))
print(Encrypted(right[0..<16], twelve))
print(Encrypted(right, longer))

// the key is looked at first, then the nonce, then the count of the encrypted bytes
print(Encrypted(right[0..<16], longer))
print(Decrypted(right, twelve))
print(Decrypted(right[0..<16], longer))
print(Decrypted(right, longer))
```

Case: [hashing/tampered-redeclared.kz](../corpus/hashing/tampered-redeclared.kz)
```kurz
data Tampered(int At)

print(1)
```

### H10 (decided, §12) `XAesGcm`

`XAesGcm.Encrypt(key, nonce, plain, associated)` and `XAesGcm.Decrypt(key, nonce, encrypted, associated)` are
the calls of H9 with a nonce of 24 bytes, XAES-256-GCM as C2SP specifies it: the first 12 bytes of the nonce
and the key make the key of the text, and the other 12 are its nonce under AES-256-GCM. A nonce so long can be
drawn at random for each text (§12). A key or a nonce of another length ends the call as in H9, with the text
`a nonce of 12 bytes, and XAES-256-GCM takes 24` or `a key of 31 bytes, and XAES-256-GCM takes 32`. Neither
this type nor `AesGcm` makes a key or a nonce: a program brings both, and `SecureRandom` gives them (H11).
*(assumed, §12: that sentence)*

Case: [hashing/xaes-gcm.kz](../corpus/hashing/xaes-gcm.kz)
```kurz
// the bytes `value` repeated `count` times
Bytes Repeated(byte value, int count) {
    mut b = Bytes()
    while b.Count < count {
        b.Add(value)
    }

    return b
}

// the two vectors of the specification, whose second takes the other way through the multiplication by x
nonce = "ABCDEFGHIJKLMNOPQRSTUVWX".Bytes
plain = "XAES-256-GCM".Bytes
print(Hex.Encode(XAesGcm.Encrypt(Repeated(1, 32), nonce, plain, Bytes())))
encrypted = XAesGcm.Encrypt(Repeated(3, 32), nonce, plain, "c2sp.org/XAES-256-GCM".Bytes)
print(Hex.Encode(encrypted))
match XAesGcm.Decrypt(Repeated(3, 32), nonce, encrypted, "c2sp.org/XAES-256-GCM".Bytes) {
    Bytes b => print(string.FromUtf8Lossy(b))
    Tampered => print("tampered")
}
```

Case: [hashing/xaes-gcm-lengths.kz](../corpus/hashing/xaes-gcm-lengths.kz)
```kurz
string Shown(Bytes | Tampered given) => match given {
    Bytes b => "{b.Count} bytes"
    Tampered => "tampered"
}

// what a call gives, or the text it ends with
string Encrypted(Bytes key, Bytes nonce) {
    return attempt { Shown(XAesGcm.Encrypt(key, nonce, "a text".Bytes, Bytes())) } else {
        Crashed c => "{c.Reason}"
    }
}

// three bytes are fewer than a tag has
string Decrypted(Bytes key, Bytes nonce) {
    return attempt { Shown(XAesGcm.Decrypt(key, nonce, "abc".Bytes, Bytes())) } else {
        Crashed c => "{c.Reason}"
    }
}

right = Sha256.Hash("a key".Bytes)
full = "twenty-four bytes of it.".Bytes
print(Encrypted(right, full))
print(Encrypted(right[0..<31], full))
print(Encrypted(right, full[0..<12]))

// the key is looked at first, then the nonce, then the count of the encrypted bytes
print(Encrypted(right[0..<31], full[0..<12]))
print(Decrypted(right, full))
print(Decrypted(right[0..<31], full[0..<12]))
print(Decrypted(right, full[0..<12]))
```

Case: [hashing/aes-gcm-tampered.kz](../corpus/hashing/aes-gcm-tampered.kz)

### H11 (decided, §12) `SecureRandom`

`SecureRandom.Key(count)` gives `count` random bytes as a `Secret<Bytes>` (H8), for a key, and
`SecureRandom.Bytes(count)` gives them as `Bytes`, for a nonce or an id that is sent openly (§12).

The bytes are the system's, fit for a key. On Linux they are those of `getrandom`, for which the call, and the thread
that makes it, waits, early in the start of a machine, until the system has gathered its randomness, where the first
keys of a map are taken without a wait (M9). Where the system refuses that call, they are those of `/dev/urandom`,
once `/dev/random` can be read, which is the same wait, so that both files have to be there. On Windows they are those
of `ProcessPrng`. A system that gives none ends the program with `random-failed`, as at a thread's first map (M9). In a
run of `kurz test` the bytes are draws of the test's seed (Y11), so that a test that failed on them fails again under
the seed its line names, and a program can set no seed. A count below 0 ends the call as a `throw` does (O6), with the
text `a count of -1 bytes, and a program asks for 0 or more`. Every program can call both, with no grant, and a
file's own declaration of `SecureRandom` is `redeclared` (V9). `SecureRandom` has no other function
(`unknown-name`). *(assumed, §12: this paragraph)*

Case: [hashing/secure-random.kz](../corpus/hashing/secure-random.kz)
```kurz
// a key is a secret, a nonce is plain
Secret<Bytes> key = SecureRandom.Key(32)
Bytes nonce = SecureRandom.Bytes(24)
print("{key.Count} {nonce.Count} {SecureRandom.Bytes(0).Count}")
print(FixedTime.Equal(key, SecureRandom.Key(32)))
print(nonce == SecureRandom.Bytes(24))
match XAesGcm.Decrypt(key, nonce, XAesGcm.Encrypt(key, nonce, "a text".Bytes, Bytes()), Bytes()) {
    Bytes b => print(string.FromUtf8Lossy(b))
    Tampered => print("tampered")
}
```

Case: [hashing/secure-random-negative.kz](../corpus/hashing/secure-random-negative.kz)
```kurz
// how many bytes a call gives, or the text it ends with
string Key(int count) {
    return attempt { "{SecureRandom.Key(count).Count} bytes" } else {
        Crashed c => "{c.Reason}"
    }
}

string Plain(int count) {
    return attempt { "{SecureRandom.Bytes(count).Count} bytes" } else {
        Crashed c => "{c.Reason}"
    }
}

print(Key(3))
print(Key(-1))
print(Plain(0))
print(Plain(-20))
```

Case: [hashing/secure-random-unknown.kz](../corpus/hashing/secure-random-unknown.kz)
```kurz
// the two calls are `Key` and `Bytes`
print(SecureRandom.Next())
```

Case: [hashing/secure-random-redeclared.kz](../corpus/hashing/secure-random-redeclared.kz)
```kurz
data SecureRandom(int At)

print(1)
```

### H12 (decided, §12) `Uuid`

`Uuid` is an id of 128 bits, the UUID of RFC 9562, C#'s `Guid`. `Uuid.New()` gives a new one whose first bits are the
time, version 7, so that new rows of a table stand beside each other; it shows when it was made (§12).
`Uuid.NewRandom()` gives a random one, version 4. `id.High` and `id.Low` are its first and its last 8 bytes, two
`ulong`, and `Uuid(high, low)` makes an id of two numbers, any id, one that is no valid version among them (§12).

`Uuid` is a `data` type of `std/`: two are equal by their bytes, and it is a key of a map (D3, M9). It is the one `data`
type that `<`, `<=`, `>` and `>=` and the sorts take (T18, X8), by its 16 bytes, `High` and then `Low`, both without a
sign, as RFC 9562 and Rust's crate `uuid` order them. Behind the time in milliseconds an id of version 7 holds the
fraction of the millisecond in 12 bits, so that two ids stand in the order of their making where a quarter of a
microsecond is between them; closer ones, ids of two machines and ids made around a change of the clock have no
order that is promised. A clock before 1970 gives the time 0. The random bits, 62 of version 7 and 122 of version 4, are
those of `SecureRandom` (H11), with its `random-failed` and its draws of the seed in a run of `kurz test`. An id is no
secret: a key or a token is made with `SecureRandom.Key`.

The text of an id is its 36 characters in lower case. `Uuid.Parse(text)` reads them in either case, an id of any version,
and gives `Uuid | ParseError`: `Empty` for an empty text and `InvalidDigit` for every other text, one with white space,
braces or `urn:uuid:` before the id and one without the hyphens among them. `Uuid` has no constant for "no id", which
`Uuid?` says, and no member for its time or its version. Every program can use it, with no grant, and a file's own
declaration of the name is `redeclared` (W1, V9). *(assumed, §12: this paragraph and the one before it)*

Case: [hashing/uuid.kz](../corpus/hashing/uuid.kz)
```kurz
string Marks(Uuid id) => "version {id.High >> 12 & 15UL}, variant {id.Low >> 62}"

// a new id starts with the time, so that a later one stands behind it
first = Uuid.New()
Environment.Sleep(2ms)
second = Uuid.New()
print(Marks(first))
print(first < second)

// a random one tells nothing of when it was made
random = Uuid.NewRandom()
print(Marks(random))
print(random == Uuid.NewRandom())
print("{random}".Bytes.Count)
```

Case: [hashing/uuid-parse.kz](../corpus/hashing/uuid-parse.kz)
```kurz
string Read(string text) {
    match Uuid.Parse(text) {
        Uuid id => return "{id}"
        ParseError e => return "{e}"
    }
}

// the digits in either case, the text in lower case
print(Read("017F22E2-79B0-7CC3-98C4-DC0C0C07398F"))
print(Read("017f22e2-79b0-7cc3-98c4-dc0c0c07398f") == Read("{Uuid(0x017F22E279B07CC3UL, 0x98C4DC0C0C07398FUL)}"))

// 36 characters and nothing beside them
print(Read(""))
print(Read("017f22e279b07cc398c4dc0c0c07398f"))
print(Read("017f22e2-79b0-7cc3-98c4-dc0c0c07398g"))
print(Read(" 017f22e2-79b0-7cc3-98c4-dc0c0c07398f"))
```

Case: [hashing/uuid-order.kz](../corpus/hashing/uuid-order.kz)
```kurz
// by the 16 bytes: `High` first, then `Low`, both without a sign
mut ids = [Uuid(2UL, 0UL), Uuid(0x8000000000000000UL, 0UL), Uuid(1UL, 0xFFFFFFFFFFFFFFFFUL), Uuid(1UL, 3UL)]
ids.Sort()
for id in ids {
    print(id)
}

mut names = Map<Uuid, string>()
names[Uuid(1UL, 3UL)] = "first"
names[Uuid(2UL, 0UL)] = "second"
print(names[Uuid(2UL, 0UL)] ?? "none")
```

Case: [hashing/uuid-order-other.kz](../corpus/hashing/uuid-order-other.kz)
```kurz
// `Uuid` is the one `data` type with an order
data OrderId(ulong High, ulong Low)

print(OrderId(1UL, 2UL) < OrderId(1UL, 3UL))
```

Case: [hashing/uuid-redeclared.kz](../corpus/hashing/uuid-redeclared.kz)
```kurz
data Uuid(ulong Value)

print(1)
```

### H13 (decided, §12) `SameBuild`

`SameBuild.Write(value)` gives the bytes of a value, a `Bytes`, and `SameBuild.Read<T>(bytes)` gives the value back, for a
file, a cache or a socket of the program's own. The bytes are the layout form of section 12: the blocks of the value as they
stand in memory, behind the name of the build that wrote them. That build alone reads them as a value, in the same process
or in another one (§12).

A read gives `T | OtherBuild | Invalid`. `OtherBuild` and `Invalid` (D18) are types without fields that every file sees.
`OtherBuild` says that the bytes name another build than the one that reads them, whatever stands behind that name, so that a
program computes its cache anew after a release. `Invalid` says that they are no value of `T`: they are too short to name a
build or do not begin as written bytes do, a value of another type was written, or what stands behind the name was cut short or
changed. Bytes changed into another value of `T` give that value *(assumed, §12: the two names, the two cases and what each
says)*.

No bytes end the process, and none give a value with a part that its type does not have. A read holds each count and each place in them to the
bytes that are left, and checks that each text is UTF-8, that each `bool`, `char`, `decimal`, `enum` and `flags` value and each case of a
union is one of its type, that no key of a map stands twice, that no two blocks overlap and that no block reaches itself (§12). That is no
proof of who wrote them: whoever can write the bytes can write any value of `T` *(assumed, §12)*. A field of a `data` type's body (D16) is
read as it was written and its initializer does not run again, so that changed bytes can hold one that the initializer does not give
*(assumed, §12)*.

Two builds are the same where the compiler and its version, the system and the processor, a test or a release build and the
text of every source are the same. The folder a program is built in and the times of its files are no part of it, and neither
is the name of the file of a program that is one file; in a program of several files the name of each stands with its text, so that one with
another name makes another build. A read makes the value in blocks of its own and leaves `bytes` as they
were. A block that a value names in two places, a list held by two fields among them, is written once and read as one, while a
text that stands in the program's source is no block and is written at each place; no value is too deep for either call. Two writes of one value can give different bytes where it holds a map, whose entries have no
order (M9). `Write` takes the type of its argument or a written one, and `Read` without a written one is `cannot-infer` (T27).
Every program can use both, with no grant, and a file's own declaration of `SameBuild` or `OtherBuild` is `redeclared` (V9). `SameBuild` has no other
member: `SameBuild.Copy(7)` is `unknown-name` (V10).
*(assumed, §12: this paragraph)*

Case: [hashing/same-build.kz](../corpus/hashing/same-build.kz)
```kurz
data Index(Map<string, List<int>> Pages, string? Note)

string Shown(Bytes given) {
    match SameBuild.Read<Index>(given) {
        Index index => return "{index.Pages["map"] ?? []}, {index.Note ?? "no note"}"
        OtherBuild => return "another build"
        Invalid => return "damaged"
    }
}

mut pages = Map<string, List<int>>()
pages["map"] = [3, 17]
bytes = SameBuild.Write(Index(pages, null))
print(Shown(bytes))

// bytes that no build wrote, and bytes of a value of another type
print(Shown(Bytes()))
print(Shown(SameBuild.Write("a text")))
```

Case: [hashing/same-build-checked.kz](../corpus/hashing/same-build-checked.kz)
```kurz
enum Level { Low, High }

flags Rights { Read, Write }

union Part(int, bool)

// the place of the first byte in which the bytes of the two values differ, which holds a part of each
int Place<T>(T one, T other) {
    first = SameBuild.Write(one)
    second = SameBuild.Write(other)
    mut i = 0
    while first[i] == second[i] {
        i = i + 1
    }

    return i
}

// `one` read with that byte set to `set`, which its type may allow there or not
string Changed<T>(T one, T other, int set) {
    mut changed = SameBuild.Write(one)
    changed[Place(one, other)] = byte(set)
    match SameBuild.Read<T>(changed) {
        OtherBuild => return "another build"
        Invalid => return "damaged"
        else => return "a value"
    }
}

print("bool: {Changed([false], [true], 1)}, {Changed([false], [true], 2)}")
print("char: {Changed(['\u0100'], ['\u0200'], 3)}, {Changed(['\u0100'], ['\u0200'], 216)}") // U+D800 is no code point of its own
print("enum: {Changed([Level.Low], [Level.High], 1)}, {Changed([Level.Low], [Level.High], 2)}")
print("flags: {Changed([Rights.Read], [Rights.Write], 3)}, {Changed([Rights.Read], [Rights.Write], 4)}")
print("decimal: {Changed([1m], [0.1m], 28)}, {Changed([1m], [0.1m], 29)}")
print("string: {Changed("a", "b", 99)}, {Changed("a", "b", 255)}")
List<Part> number = [1]
List<Part> truth = [true]

// the number of a union's case is the compiler's own: that of the other case is one, and the first that neither of the two has is none
place = Place(number, truth)
ofNumber = SameBuild.Write(number)[place]
ofTruth = SameBuild.Write(truth)[place]
mut none = 0
while none == ofNumber || none == ofTruth {
    none = none + 1
}

print("union: {Changed(number, truth, ofTruth)}, {Changed(number, truth, none)}")

// two keys of a map that read alike: the last place of 1002, since the value stands last, behind the name of the build
mut names = Map<int, string>()
names[1001] = "one"
names[1002] = "two"
mut bytes = SameBuild.Write(names)
mut at = bytes.Count - 2
while bytes[at] != 234 || bytes[at + 1] != 3 {
    at = at - 1
}

for first in [235, 233] { // the key 1003, which the map does not have, and 1001, which it has
    bytes[at] = byte(first)
    match SameBuild.Read<Map<int, string>>(bytes) {
        OtherBuild => print("another build")
        Invalid => print("map: damaged")
        else => print("map: a value")
    }
}
```

Case: [hashing/same-build-body.kz](../corpus/hashing/same-build-body.kz)
```kurz
int Twice(int cents) {
    print("computed for {cents}")
    return cents * 2
}

data Price(int Cents) {
    pub int Double = Twice(Cents)
}

price = Price(4)
bytes = SameBuild.Write(price)
match SameBuild.Read<Price>(bytes) {
    Price read => print("{read}, {read == price}")
    OtherBuild => print("another build")
    Invalid => print("damaged")
}
```

Case: [hashing/same-build-damaged.kz](../corpus/hashing/same-build-damaged.kz)
```kurz
data Line(string Text, bool Marked, int? Count)

mut Map<string, List<Line>> lines = Map<string, List<Line>>()
lines["first"] = [Line("one", true, 1), Line("two", false, null)]
bytes = SameBuild.Write(lines)

// 1 for a value, 2 for the bytes of another build and 3 for damaged ones
int Outcome(Bytes given) {
    match SameBuild.Read<Map<string, List<Line>>>(given) {
        Map<string, List<Line>> read => return read.Count
        OtherBuild => return 2
        Invalid => return 3
    }
}

// one bit changed, wherever it stands: a value, another build or damaged bytes, and never a crash
mut counts = [0, 0, 0, 0]
for i in 0..<bytes.Count {
    for bit in 0..7 {
        mut changed = bytes
        changed[i] = byte(int(bytes[i]) ^ (1 << bit))
        outcome = Outcome(changed)
        counts[outcome] = counts[outcome] + 1
    }
}

print(counts[1] > 0)
print(counts[2] > 0)
print(counts[3] > 0)

// cut short at any length, they are no value
mut whole = 0
for i in 0..<bytes.Count {
    if Outcome(bytes[0..<i]) != 3 {
        whole = whole + 1
    }
}

print(whole)
```

Case: [hashing/same-build-shared.kz](../corpus/hashing/same-build-shared.kz)
```kurz
data Tree(Tree? Left, Tree? Right)

// each tree holds the one before twice, a trillion ways down through forty blocks
mut Tree tree = Tree(null, null)
for i in 0..<40 {
    tree = Tree(tree, tree)
}

bytes = SameBuild.Write(tree)
print(bytes.Count < 4096)
match SameBuild.Read<Tree>(bytes) {
    Tree read => print(SameBuild.Write(read) == bytes)
    OtherBuild => print("another build")
    Invalid => print("damaged")
}

// as deep as a value is, no stack bounds it
data Chain(int Value, Chain? Next)
mut Chain chain = Chain(0, null)
for i in 1..10000 {
    chain = Chain(i, chain)
}

match SameBuild.Read<Chain>(SameBuild.Write(chain)) {
    Chain read => print(read.Value)
    OtherBuild => print("another build")
    Invalid => print("damaged")
}
```

Case: [hashing/same-build-untyped.kz](../corpus/hashing/same-build-untyped.kz)
```kurz
match SameBuild.Read(Bytes()) {
    else => print("which type?")
}
```

Case: [hashing/same-build-unknown.kz](../corpus/hashing/same-build-unknown.kz)
```kurz
print(SameBuild.Copy(7))
```

Case: [hashing/same-build-redeclared.kz](../corpus/hashing/same-build-redeclared.kz)
```kurz
data SameBuild(int Number)

print(1)
```

Case: [hashing/other-build-redeclared.kz](../corpus/hashing/other-build-redeclared.kz)
```kurz
data OtherBuild(int Number)

print(1)
```

### H14 (assumed, §12) Which types `SameBuild` writes

`SameBuild` writes and reads numbers, `bool`, `char`, strings, times, `enum` and `flags` values, `null`, and the unions, lists,
maps and `data` values of these, which all cross between two actors with no word (U12). A value of a derived type stays one where
its base's type is written (D6), one of a generic type among them, each instance of which that the program builds counts as a derived type.

These types are `no-bytes` at the call: an actor's reference, whose actor lives in this process, a function value, a value
of an interface's type and a mutable instance of a class, a pointer, a handle of the system, a `File` among them, a hasher
and a command, and a `Secret<T>` (H8), which the bytes would show. The error stands also where the type holds such a value deep in it, in a field, in a
case of a union, as an item of a list or of a map, in a type argument or in a type that derives from a field's, and it names that
part and the field that leads to it. In a generic function it stands at the call that gives `T` such a type, as an error of a copy
does (T33). A read whose `T` is `OtherBuild` or `Invalid` itself, or a union written with one of them as a case, is `no-bytes` too, since the
outcome would not say whether the read or the value gave it; a named union with such a case is a type of its own (D22), and its value is no outcome.

*(assumed, §12: this rule)* Whether an immutable instance of a class, a `weak` reference, a `TextBuilder` and a vector have such
bytes is open (§14): they could have them, as they cross between two actors, or be `no-bytes`. A compiler says `not supported` to them, as both
do, and gives no `no-bytes`, which this rule does not decide for them.

Case: [hashing/same-build-kinds.kz](../corpus/hashing/same-build-kinds.kz)
```kurz
enum Level { Low = -3, High = 900 }

flags Rights { Read, Write, Run }

data Shape(string Name)
data Circle(double Radius) : Shape
data Square(decimal Side, bool Filled) : Shape

data Chain(int Value, Chain? Next)

data Nothing

union Json(Nothing, bool, double, string, List<Json>, Map<string, Json>)

// a value written and read, as text beside the value's own
void Turn<T>(string name, T value) {
    match SameBuild.Read<T>(SameBuild.Write(value)) {
        T read => print("{name}: {"{read}" == "{value}"}")
        OtherBuild => print("{name}: another build")
        Invalid => print("{name}: damaged")
    }
}

Turn("numbers", [1, -2, 2147483647])
List<double> reals = [0.5, 0.0 / 0.0, -0.0]
Turn("reals", reals)
List<decimal> prices = [0.10m, -79228162514264337593543950335m]
Turn("prices", prices)
Turn("letters", ['a', 'ü', '€'])
List<duration> times = [1ms, -2h]
Turn("times", times)
Turn("texts", ["", "one", "one", "zwölf"])
Turn("levels", [Level.Low, Level.High])
Turn("rights", Rights.Read | Rights.Run)
Turn("chain", Chain(1, Chain(2, null)))

// a value of a derived type stays one
List<Shape> shapes = [Circle("c", 1.5), Square("s", 2.25m, true), Shape("plain")]
Turn("shapes", shapes)

mut fields = Map<string, Json>()
fields["a"] = 1.5
Json json = [true, Nothing, fields, "end"]
Turn("json", json)
```

Case: [hashing/same-build-generic.kz](../corpus/hashing/same-build-generic.kz)
```kurz
data Shape(string Name)
data Marked<T>(T Mark) : Shape
data Circle(double Radius) : Shape

data Node<T>(T Value, Node<T>? Next)

data Box<T>(T Item)
union Tree(int, Box<Tree>, List<Tree>)

// a value written and read, as text beside the value's own
bool Same<T>(T value) => match SameBuild.Read<T>(SameBuild.Write(value)) {
    T read => "{read}" == "{value}"
    OtherBuild => false
    Invalid => false
}

// each instance of a generic type that derives stands beside the other types of the relation
List<Shape> shapes = [Marked("a", 1), Marked("b", ["one", "two"]), Circle("c", 1.5)]
print("shapes: {Same(shapes)} {shapes.Count}")

// one that holds itself, by its fields or by its type argument
print("tree: {Same(Node("one", Node("two", null)))}")
Tree tree = Box<Tree>([1, Box<Tree>(2)])
print("boxed: {Same(tree)}")

// one instance is no other
print("pair: {Same([Marked("a", 1L)])}")
match SameBuild.Read<Marked<int>>(SameBuild.Write(Marked("a", 1L))) {
    Invalid => print("another type: true")
    else => print("another type: false")
}
```

Case: [hashing/same-build-actor.kz](../corpus/hashing/same-build-actor.kz)
```kurz
actor Desk {
    pub int Free() => 1
}

data Office(string Name, Desk At)

print(SameBuild.Write(Office("first", spawn Desk())).Count)
```

Case: [hashing/same-build-function.kz](../corpus/hashing/same-build-function.kz)
```kurz
next = (int n) => n + 1
print(SameBuild.Write(next).Count)
```

Case: [hashing/same-build-interface.kz](../corpus/hashing/same-build-interface.kz)
```kurz
interface Named {
    string Name()
}

data Office(Named Owner)

void Keep(Office office) {
    print(SameBuild.Write(office).Count)
}

print(1)
```

Case: [hashing/same-build-mutable.kz](../corpus/hashing/same-build-mutable.kz)
```kurz
class Counter(mut int Value)

data Page(string Title, Counter Visits)

print(SameBuild.Write(Page("start", Counter(1))).Count)
```

Case: [hashing/same-build-copy-without.kz](../corpus/hashing/same-build-copy-without.kz)
```kurz
int Size<T>(T value) => SameBuild.Write(value).Count

print(Size("a text") > 0)
next = (int n) => n + 1
print(Size(next))
```

Case: [hashing/same-build-secret-field.kz](../corpus/hashing/same-build-secret-field.kz)
```kurz
data Login(string Name, Secret<string> Password)

void Keep(Login login) {
    print(SameBuild.Write(login).Count)
}

Keep(Login("ada", Secret("word")))
```

Case: [hashing/same-build-secret-case.kz](../corpus/hashing/same-build-secret-case.kz)
```kurz
data Key(Secret<Bytes> Bytes)

void Keep(string | Key found) {
    print(SameBuild.Write(found).Count)
}

Keep("none")
```

Case: [hashing/same-build-secret-item.kz](../corpus/hashing/same-build-secret-item.kz)
```kurz
void Keep(Map<string, List<Secret<string>>> words) {
    print(SameBuild.Write(words).Count)
}

Keep(Map<string, List<Secret<string>>>())
```

Case: [hashing/same-build-secret-argument.kz](../corpus/hashing/same-build-secret-argument.kz)
```kurz
data Pair<A, B>(A First, B Second)

match SameBuild.Read<Pair<int, Secret<string>>>(Bytes()) {
    else => print(1)
}
```

Case: [hashing/same-build-secret-derived.kz](../corpus/hashing/same-build-secret-derived.kz)
```kurz
data Shape(string Name)
data Marked(Secret<string> Mark) : Shape

void Keep(Shape shape) {
    print(SameBuild.Write(shape).Count)
}

Keep(Shape("plain"))
```

Case: [hashing/same-build-secret-second.kz](../corpus/hashing/same-build-secret-second.kz)
```kurz
data Shape(string Name)
data Marked<T>(T Mark) : Shape

// the program builds two instances of the derived type, and the second one holds the secret
print(Marked("a", 1).Mark)
print(Marked("b", Secret("c")).Name)
print(SameBuild.Write(Shape("plain")).Count)
```

Case: [hashing/same-build-secret-instance.kz](../corpus/hashing/same-build-secret-instance.kz)
```kurz
data Shape(string Name)
data Marked<T>(T Mark) : Shape

// a value of the base may hold the instance the program builds
Shape kept = Marked("a", Secret("b"))
print(SameBuild.Write(kept).Count)
```

Case: [hashing/same-build-own-invalid-copy.kz](../corpus/hashing/same-build-own-invalid-copy.kz)
```kurz
// the function itself is right, and the type that a call gives it can be `OtherBuild`, `Invalid` or a union with one of them, so that the error stands at that call
string Told<T>(Bytes from) {
    match SameBuild.Read<T>(from) {
        OtherBuild => return "another build"
        Invalid => return "damaged"
        else => return "a value"
    }
}

bytes = SameBuild.Write(7)
print(Told<int>(bytes))
print(Told<int | Invalid>(bytes))
```

Case: [hashing/same-build-own-invalid.kz](../corpus/hashing/same-build-own-invalid.kz)
```kurz
// the read says `Invalid` of the bytes, and the type says it of the value
match SameBuild.Read<int | Invalid>(Bytes()) {
    else => print(1)
}
```

### H15 (decided, §12) `Binary`, the numbered form

`Binary.Write(value)` gives the bytes of a value, a `Bytes`, and `Binary.Read<T>(bytes)` gives the value back, in another build and another release of a program too, where
`SameBuild` (H13) writes for its own build alone (§12). The bytes name each field of a `data` value by the number of its `DataId` (D26) and each case of a union by its own, and
hold no name, so that a field and a case may be renamed and moved, and a field with a new number and a default value may be added, while both releases read each other's bytes. The
bytes say no more of a field than its number and its width, so that a number that another field takes, and a field that gets another type of its width, are not seen as such: older
bytes that are a value of the new type too are read as that value, and any other bytes give the error they have for it, an `int` that is now an `enum` an `UnknownValue` *(assumed,
§12)*. A field of the primary constructor without a number, and a case of a union without one, a union written with `|` among them, is `const-assert-failed` (T37) at the call,
which names the type.

A read passes over a field whose number it does not know, and gives a field that the bytes do not hold its default value (§12). It gives
`T | BinaryError | Invalid`: `Invalid` where the value breaks a constraint of its type (T33), and a `BinaryError` where the bytes are no value
of `T`, `data BinaryError(BinaryKind Kind, string Path, int At)`: what is wrong, the way to it from the root, `$.Names[1]`, and the byte
where it stands. Its `Text()` is the three in one line, `missing field: $[0].Count at 7`. `Kind` is one of these:

| `BinaryKind` | the bytes |
|---|---|
| `UnknownVersion` | do not begin with a version of the form that the program reads |
| `Cut` | end inside of the value |
| `Malformed` | hold what no value is written as, a `bool` of 2 among them |
| `MissingField` | lack a field that has no default value |
| `FieldTwice` | hold a field of the type two times |
| `WrongWidth` | hold a field, or the items of a list or the keys and values of a map, at another width than the type has |
| `UnknownCase` | name a case that the union does not have |
| `UnknownValue` | hold a number that no value of the `enum` has, or a bit that no name of the `flags` type has |
| `InvalidText` | hold a text that is not UTF-8 |
| `KeyTwice` | hold a key of a map two times |
| `TooDeep` | hold values more than 128 levels inside one another |
| `LeftOver` | go on after the value |

`Path` has `.Name` for a field and `[1]` for the second item of a list and for the second entry of a map, its key and its value alike, and nothing for a case of a union, for a
field with `[DataValue]` (D27) and for the value of a `T?`. `At` counts the bytes from 0, the version among them, and is the first byte of what is wrong: of the number of a case,
of a key that a map or a `data` value has a second time, the length of a map's key among its bytes, of a value that is none, of a value that is one level too deep, of what stands
behind the value, and the first byte of a text that is not UTF-8. For `WrongWidth` it is the byte behind the key of the field, or the one before the items or the entries; for `Cut`
where the value begins that the bytes end in, or the length that reaches too far, and for a varint the end of the bytes; for `MissingField` the byte behind the field that was read
before it, or the first of the `data` value where none was. The end of a length is the end of the bytes for the value inside of it: one that needs more is `Cut`, and one that needs
fewer is `LeftOver`.

A read takes the parts in the order in which the type has them, and tells the first thing it finds: the fields of a `data` value as they are declared, wherever they stand in the
bytes, each with all it holds, and once all are read, that a field stands two times.

No bytes give a value with a part that its type does not have, and none end the process where its stack holds 128 levels of the type. *(assumed, §12: the sentence on any
bytes, the kinds, their order and texts, what `Path` and `At` are for each, the order of a read, and `Text()`)*

The bytes begin with the version, 1, and the value stands from there to their end. Numbers stand with the lowest byte first, and a
varint is a number of at most 32 bits with 7 bits to a byte, the lowest first, each byte but the last with 128 added, in no more bytes than it needs.

| A value of | is |
|---|---|
| a number type, `bool`, `char`, `duration`, `timestamp`, `longduration`, `longtimestamp` | the bytes of its type: a `bool` 0 or 1, a `char` the 4 bytes of its code point, a `decimal` the four `uint` of its `DecimalBits` (T41), `Low` first, so that its scale is kept and 3.5 and 3.50 are different bytes, a time its nanoseconds, a `timestamp` and a `longtimestamp` from 1970 on |
| an `enum` and a `flags` type | its number, 4 bytes, so that an `enum` that numbers none of its values is `enum-number` (D20) at the call, and one with a `DataId` before a value that gives a number is `const-assert-failed` there, since the bytes hold the number of the declaration (D26) |
| `string` | its UTF-8 |
| `List<V>` and `Bytes` | a byte with the width of an item, 1 to 6 as in a key, then its items one after another, with no count before them |
| `Map<K, V>` | a byte with the width of a key times 8 and that of a value, then its keys and values in turns, in no order (M9) |
| a `data` type | the fields of its primary constructor in the order of their declaration, those it has from its base before its own (D7), each behind its key, the varint of its number times 8 and a width: 0 for a `null`, which has no bytes, 1 to 5 for 1, 2, 4, 8 and 16 bytes, and 6 for a length, a varint, and as many bytes |
| a `data` type whose one field has `[DataValue]` (D27) | the value of that field, which gives the width, counts as no level and needs no number |
| a union | the number of its case, a varint, and the value of that case |
| `T?` outside of a field | nothing for `null`, else a byte 1 and the value |

An item of a list, a key and a value of a map whose type has one width, a number among them, stands as it is, and any other behind its
length, a varint. The items have that byte before them, and no count (§12): a list read as one of items of another width
is `WrongWidth`, as a field is, and a change that keeps the width, an `int` read as a `float`, is not seen.

These types have no numbered form, and a call with a type that is or holds one is `no-bytes`, as one of `SameBuild` is (H14), at the call, which names the way to the field
that holds it, `Order.Lines.Price`: a class, a `TextBuilder`, an actor and an interface, a function value, a pointer, a handle of the system, a vector, an `instant`, which
means nothing in another process, a secret (H8), which the bytes would show, and a `data` type with a field in its body (D16), a private one too, which a read could
not give back. A `data` type that others derive from is `const-assert-failed`, since the bytes would hold the fields of the base alone: a
union of the types says which one a value is. A value more than 128 levels deep, each `data` value, list, map and union one, raises
`thrown` at the write. Both calls go into a value by recursion, and need more stack at each level for a type with more fields: an actor's
2 MiB (U1) hold the 128 levels of the type of 8 fields in the case `hashing/binary-128-levels.kz`, built without `--release`, and where a
stack is too small for its type, the call ends as any recursion does, `stack-overflow`. Every file sees `Binary`, `BinaryError` and `BinaryKind`, and a file's own declaration of one is `redeclared` (V9);
`Write` takes the type of its argument or a written one, and `Read` without a written one is `cannot-infer` (T27).

*(assumed, §12: the version, the table of the bytes but for the byte before the items, the types without a form, those with a field in their body among them, the limit of 128 and this rule's ids)*


Case: [hashing/binary.kz](../corpus/hashing/binary.kz)
```kurz
enum Plan { Free = 1, Pro = 2 }

data Card([DataId(Number: 1)] string Digits)

data Invoice([DataId(Number: 1)] long Due, [DataId(Number: 2)] string? Note)

union Payment([DataId(Number: 1)] Card, [DataId(Number: 2)] Invoice)

data Line([DataId(Number: 1)] string Name, [DataId(Number: 2)] int Count, [DataId(Number: 3)] int Cents)

data Order([DataId(Number: 1)] int Id, [DataId(Number: 2)] Plan Plan, [DataId(Number: 3)] List<Line> Lines, [DataId(Number: 4)] Payment Paid)

order = Order(7, Plan.Pro, [Line("Tea", 2, 350), Line("Cup", 1, 1200)], Invoice(99, "soon"))
bytes = Binary.Write(order)
print(Hex.Encode(bytes))
match Binary.Read<Order>(bytes) {
    Order read => print("{(read == order ? "the same" : "another")}\n{read}")
    BinaryError e => print(e.Text())
    Invalid => print("invalid")
}
```

Case: [hashing/binary-stands-for.kz](../corpus/hashing/binary-stands-for.kz)
```kurz
// one release stored the numbers and the texts themselves, and the next one gives each a type of its own
data OldOrder([DataId(Number: 1)] long Id, [DataId(Number: 2)] List<string> Tags, [DataId(Number: 3)] long? Next)

data OrderId([DataValue] long Value)

data Tag([DataValue] string Text)

data Order([DataId(Number: 1)] OrderId Id, [DataId(Number: 2)] List<Tag> Tags, [DataId(Number: 3)] OrderId? Next)

data Small([DataValue] int Value)

data SmallOrder([DataId(Number: 1)] Small Id)

data Root([DataValue] List<Root> Under)

string Shown<T>(Bytes bytes) => match Binary.Read<T>(bytes) {
    BinaryError e => e.Text()
    Invalid => "invalid"
    T read => "{read}"
}

old = Binary.Write(OldOrder(7, ["new", "paid"], null))
print("{old.Count} bytes, the same as before: {Binary.Write(Order(OrderId(7), [Tag("new"), Tag("paid")], null)) == old}")
print(Shown<Order>(old))
print(Shown<OldOrder>(Binary.Write(Order(OrderId(7), [Tag("new"), Tag("paid")], OrderId(8)))))
mut counts = Map<long, int>()
counts[7] = 2
print(Shown<Map<OrderId, int>>(Binary.Write(counts)))
print(Shown<SmallOrder>(old))
print(Shown<Root>(Binary.Write(Root([Root([])]))))
```

Case: [hashing/binary-places.kz](../corpus/hashing/binary-places.kz)
```kurz
// where a read ends for each thing that can be wrong with the bytes
enum Plan { Free = 1, Pro = 2 }

data Row([DataId(Number: 1)] int Count, [DataId(Number: 2)] int Size)
data Held([DataId(Number: 1)] Map<string, int> Names)
data Listed([DataId(Number: 1)] List<string> Tags)
data Sized([DataId(Number: 1)] long Count)
data Planned([DataId(Number: 1)] Plan Plan)
data Id([DataValue] int Value)
data Ids([DataId(Number: 1)] List<Id> All)
data Bool([DataId(Number: 1)] bool On)
union Pay([DataId(Number: 1)] Row, [DataId(Number: 2)] Bool)

string Shown<T>(string name, Bytes bytes) => match Binary.Read<T>(bytes) {
    BinaryError e => "{name}: {e.Text()}"
    Invalid => "{name}: invalid"
    T read => "{name}: {read}"
}

Bytes Of(List<int> numbers) {
    mut bytes = Bytes()
    for n in numbers {
        bytes.Add(byte(n))
    }

    return bytes
}

print(Shown<Row>("version", Of([2, 11, 1, 0, 0, 0])))
print(Shown<Row>("cut in the second", Of([1, 11, 1, 0, 0, 0, 19, 1, 0])))
print(Shown<Row>("cut in a varint", Of([1, 11, 1, 0, 0, 0, 147])))
print(Shown<Row>("missing second", Of([1, 11, 1, 0, 0, 0])))
print(Shown<Row>("missing first, second stands", Of([1, 19, 1, 0, 0, 0])))
print(Shown<Row>("first twice and second missing", Of([1, 11, 1, 0, 0, 0, 11, 2, 0, 0, 0])))
print(Shown<Row>("first twice", Of([1, 11, 1, 0, 0, 0, 11, 2, 0, 0, 0, 19, 3, 0, 0, 0])))
print(Shown<Row>("second of width 4 stands first", Of([1, 20, 1, 0, 0, 0, 0, 0, 0, 0, 11, 1, 0, 0, 0])))
print(Shown<Sized>("field of another width", Of([1, 11, 1, 0, 0, 0])))
print(Shown<List<long>>("list of another width", Of([1, 3, 1, 0, 0, 0])))
print(Shown<Listed>("text not UTF-8", Of([1, 14, 5, 6, 1, 97, 1, 255])))
print(Shown<Listed>("length too far", Of([1, 14, 4, 6, 1, 97, 9])))
print(Shown<Held>("key twice", Of([1, 14, 13, 51, 1, 97, 1, 0, 0, 0, 1, 97, 2, 0, 0, 0])))
print(Shown<Held>("value of an entry cut", Of([1, 14, 10, 51, 1, 97, 1, 0, 0, 0, 1, 98, 2])))
print(Shown<Planned>("no value of the enum", Of([1, 11, 7, 0, 0, 0])))
print(Shown<Ids>("item of a type that stands for its field", Of([1, 14, 4, 3, 1, 0, 0])))
print(Shown<Pay>("number of no case", Of([1, 3, 11, 1, 0, 0, 0])))
print(Shown<Pay>("in a case", Of([1, 2, 9, 2])))
print(Shown<List<int?>>("too short a length", Of([1, 6, 3, 1, 5, 0])))
print(Shown<List<int?>>("too long a length", Of([1, 6, 6, 1, 5, 0, 0, 0, 0])))
print(Shown<int>("behind the value", Of([1, 5, 0, 0, 0, 9])))
```

Case: [hashing/binary-releases.kz](../corpus/hashing/binary-releases.kz)
```kurz
// a type as a release wrote it, and as the release after it has it: a field renamed, moved, and one added with a default
data OldLine([DataId(Number: 1)] string Name, [DataId(Number: 2)] int Count)

data Line([DataId(Number: 2)] int Count, [DataId(Number: 1)] string Label, [DataId(Number: 3)] int Left = 9)

data Cat([DataId(Number: 1)] int Lives)

data Dog([DataId(Number: 1)] string Name)

data Fish([DataId(Number: 1)] bool Wet)

union OldPet([DataId(Number: 1)] Cat, [DataId(Number: 2)] Dog)

union Pet([DataId(Number: 3)] Fish, [DataId(Number: 2)] Dog, [DataId(Number: 1)] Cat)

data Name([DataId(Number: 1)] string Text)

string Shown<T>(Bytes bytes) => match Binary.Read<T>(bytes) {
    BinaryError e => e.Text()
    Invalid => "invalid"
    T read => "{read}"
}

print(Shown<List<Line>>(Binary.Write([OldLine("Tea", 2)])))
print(Shown<List<OldLine>>(Binary.Write([Line(1, "Cup", 4)])))
Pet dog = Dog("Rex")
Pet fish = Fish(true)
print(Shown<OldPet>(Binary.Write(dog)))
print(Shown<OldPet>(Binary.Write(fish)))
print(Shown<List<OldLine>>(Binary.Write([Name("Ann")])))
```

Case: [hashing/binary-generic.kz](../corpus/hashing/binary-generic.kz)
```kurz
data Box<T>([DataId(Number: 1)] T Held)

// functions of the program that hand their own type on
T? Again<T>(T value) {
    match Binary.Read<T>(Binary.Write(value)) {
        T again => return again
        BinaryError => return null
        Invalid => return null
    }
}

void Show<T>(Bytes bytes) {
    match Binary.Read<T>(bytes) {
        T held => print(held)
        BinaryError e => print("{e.Kind} at {e.At}")
        Invalid => print("invalid")
    }
}

box = Box([1, 2, 3])
read = Again(box)
print("{Binary.Write(Box(7L)).Count - 2} {read == box}")
Show<Box<List<int>>>(Binary.Write(box))
Show<int>(Bytes())
mut bytes = Binary.Write(box)
bytes[0] = 2
Show<Box<List<int>>>(bytes)
```

Case: [hashing/binary-kinds.kz](../corpus/hashing/binary-kinds.kz)
```kurz
flags Rights { Read, Write, Admin }

enum Plan { Free = 1, Pro = 2 }

data Numbers([DataId(Number: 1)] sbyte A, [DataId(Number: 2)] byte B, [DataId(Number: 3)] short C, [DataId(Number: 4)] ushort D,
    [DataId(Number: 5)] uint E, [DataId(Number: 6)] ulong F, [DataId(Number: 7)] float G, [DataId(Number: 8)] double H, [DataId(Number: 9)] decimal I)

data Times([DataId(Number: 1)] duration A, [DataId(Number: 2)] timestamp B, [DataId(Number: 3)] longduration C, [DataId(Number: 4)] longtimestamp D)

mut right = 0
mut all = 0

// whether a value read from its own bytes is shown as it was
void Same<T>(T value, mut int right, mut int all) {
    all = all + 1
    read = Binary.Read<T>(Binary.Write(value)) else {
        BinaryError e => return
        Invalid => return
    }
    right = "{read}" == "{value}" ? right + 1 : right
}

print(Hex.Encode(Binary.Write(-5)))
print(Hex.Encode(Binary.Write([1, 2])))
print(Hex.Encode(Binary.Write(["a", "bc"])))
print(Hex.Encode(Binary.Write("ß")))
print(Hex.Encode(Binary.Write([true, false, true, false])))
mut marks = Map<int, string?>()
marks[123] = null
print(Hex.Encode(Binary.Write(marks)))
List<int?> some = [null, 4]
print(Hex.Encode(Binary.Write(some)))
Same(Numbers(-5, 200, -300, 60000, 4000000000u, 18000000000000000000uL, 1.25f, -0.0, 3.50m), mut right, mut all)
Same(Times(-3s, timestamp.FromUnixSeconds(-5), 90000days, timestamp.FromUnixSeconds(7)), mut right, mut all)
Same('ß', mut right, mut all)
Same(Rights.Read | Rights.Admin, mut right, mut all)
Same(Plan.Pro, mut right, mut all)
Same(marks, mut right, mut all)
Same([[1], List<int>(), [2, 3]], mut right, mut all)
Same(some, mut right, mut all)
Same("text", mut right, mut all)
Same(Uuid(1uL, 2uL), mut right, mut all)
Same(Bytes(), mut right, mut all)

// lists of the types whose items are copied at once, of 1, 2 and more items, and of one that is not
List<short> shorts = [-300]
List<ushort> ushorts = [60000, 7]
List<uint> uints = [4000000000u, 1u, 2u]
List<long> longs = [-5L, 9000000000000000000L]
List<ulong> ulongs = [18000000000000000000uL]
List<float> floats = [1.25f, -0.0f, 3f, 4f, 5f]
List<sbyte> sbytes = [-5, 7]
Same(shorts, mut right, mut all)
Same(ushorts, mut right, mut all)
Same([-1, 2, 3, 4, 5, 6, 7], mut right, mut all)
Same(uints, mut right, mut all)
Same(longs, mut right, mut all)
Same(ulongs, mut right, mut all)
Same(floats, mut right, mut all)
Same([1.5, -2.25, 0.1], mut right, mut all)
Same(sbytes, mut right, mut all)
print("{right} of {all}")
```

Case: [hashing/binary-damaged.kz](../corpus/hashing/binary-damaged.kz)
```kurz
data Order([DataId(Number: 1)] int Id, [DataId(Number: 2)] List<string> Names)

enum Plan { Free = 1, Pro = 2 }

data Nested([DataId(Number: 1)] List<Nested> Inside)

string Shown<T>(string hex) {
    bytes = Hex.Decode(hex) else {
        HexError e => return "no bytes"
    }
    return match Binary.Read<T>(bytes) {
        BinaryError e => e.Text()
        Invalid => "invalid"
        T read => "{read}"
    }
}

print(Shown<Order>(""))
print(Shown<Order>("02"))
print(Shown<Order>("01"))
print(Shown<Order>("010b07"))
print(Shown<Order>("010c0700000000000000"))
print(Shown<Order>("010b07000000"))
print(Shown<Order>("010b070000001605060261620561"))
print(Shown<Order>("010b0700000016030601ff"))
print(Shown<Order>("010b070000001600"))
print(Shown<Order>("010b070000001601060b08000000"))
print(Shown<bool>("010101"))
print(Shown<bool>("0102"))
print(Shown<Plan>("0103000000"))
print(Shown<Map<int, int>>("011b01000000020000000100000002000000"))

// an item that the bytes do not hold whole, and one that is no value of its type
print(Shown<List<int>>("010301000000020000"))
print(Shown<List<int>>("01030100000002000000"))
print(Shown<List<bool>>("0101010002"))

// items of another width than the type's: 2 `int`s as one `long`, two texts of 8 bytes in all as two `int`s, and entries with `int` values as ones with
// `long`; and the items of a list inside of another one
print(Shown<List<long>>("01030100000002000000"))
print(Shown<List<int>>("01060354656103437570"))
print(Shown<Map<int, long>>("011b010000000a000000"))
print(Shown<List<List<long>>>("0106050301000000"))

// the bytes behind their length, as an item of a list and a field stand
Bytes Counted(Bytes held) {
    mut bytes = Bytes()
    if held.Count > 127 {
        bytes.Add(byte(held.Count % 128 + 128))
    }

    bytes.Add(byte(held.Count > 127 ? held.Count / 128 : held.Count))
    bytes.AddRange(held)
    return bytes
}

// 65 values inside one another, each in a list, which begins with the width of its items
mut nested = Bytes()
for i in 0..<65 {
    mut around = Hex.Decode("0e") else {
        HexError e => return
    }
    mut items = Hex.Decode("06") else {
        HexError e => return
    }
    if i > 0 {
        items.AddRange(Counted(nested))
    }
    around.AddRange(Counted(items))
    nested = around
}
mut deep = Hex.Decode("01") else {
    HexError e => return
}
deep.AddRange(nested)
match Binary.Read<Nested>(deep) {
    Nested read => print(read.Inside.Count)
    BinaryError e => print(e.Kind == BinaryKind.TooDeep ? "too deep" : e.Text())
    Invalid => print("invalid")
}
```

Case: [hashing/binary-in-tests.kz](../corpus/hashing/binary-in-tests.kz)
```kurz
class Clock {
    pub int Hour() => 12
}

data Visit([DataId(Number: 1)] int Hour, [DataId(Number: 2)] string Who = "nobody")

Bytes Kept(Clock clock) => Binary.Write(Visit(clock.Hour(), "ann"))

test "a value goes through its bytes" {
    visit = Binary.Read<Visit>(Kept(Clock())) else {
        BinaryError e => throw e.Text()
        Invalid => throw "invalid"
    }
    check visit == Visit(12, "ann")
    check visit.Who == "ann"
}

test "bytes that end too soon name the field" {
    bytes = Kept(Clock())
    match Binary.Read<Visit>(bytes[0..4]) {
        Visit => check false
        BinaryError e => check e == BinaryError(BinaryKind.Cut, "$.Hour", 2)
        Invalid => check false
    }
}
```

Case: [hashing/binary-names-of-a-program.kz](../corpus/hashing/binary-names-of-a-program.kz)
```kurz
// the names of the library's own functions and types are free for a program
class BinaryReader(int Of) {
    pub int Width => Of
}

string PutValue(int value) => "own {value}"

int Deeper(int depth) => depth

data Order([DataId(Number: 1)] int Id)

print(Hex.Encode(Binary.Write(Order(Deeper(7)))))
print(PutValue(BinaryReader(7).Width))
```

Case: [hashing/binary-field-without-number.kz](../corpus/hashing/binary-field-without-number.kz)
```kurz
data Line([DataId(Number: 1)] string Name, int Count)

data Order([DataId(Number: 1)] List<Line> Lines)

print(Binary.Write(Order([Line("Tea", 2)])))
```

Case: [hashing/binary-case-without-number.kz](../corpus/hashing/binary-case-without-number.kz)
```kurz
data Card([DataId(Number: 1)] string Digits)

union Payment([DataId(Number: 1)] Card, string)

data Order([DataId(Number: 1)] Payment Paid)

match Binary.Read<Order>(Bytes()) {
    Order read => print(read)
    BinaryError e => print(e)
    Invalid => print("invalid")
}
```

Case: [hashing/binary-derived.kz](../corpus/hashing/binary-derived.kz)
```kurz
data Animal([DataId(Number: 1)] string Name)
data Dog([DataId(Number: 2)] int Age) : Animal
data Farm([DataId(Number: 1)] List<Animal> Animals)

// the bytes of an `Animal` would hold its name alone, whether it is a `Dog` or not
bytes = Binary.Write(Farm([Dog("Rex", 7)]))
print(bytes.Count)
```

Case: [hashing/binary-any-bytes.kz](../corpus/hashing/binary-any-bytes.kz)
```kurz
enum Plan { Free = 1, Pro = 2 }
flags Marks { New, Sold }
data Card([DataId(Number: 1)] string Owner, [DataId(Number: 2)] char? Mark)
data Invoice([DataId(Number: 1)] long Due)
union Payment([DataId(Number: 1)] Card, [DataId(Number: 2)] Invoice)
data Line([DataId(Number: 1)] string Name, [DataId(Number: 2)] decimal Price = 1.5m, [DataId(Number: 20)] bool Taxed = true)
data Order([DataId(Number: 1)] long Id, [DataId(Number: 2)] Plan Plan, [DataId(Number: 3)] List<Line> Lines, [DataId(Number: 4)] Payment? Paid, [DataId(Number: 5)] Marks Marks)
data Tree([DataId(Number: 1)] string Name, [DataId(Number: 2)] List<Tree> Under, [DataId(Number: 3)] Map<string, int> Counts)
data Times([DataId(Number: 1)] timestamp At, [DataId(Number: 2)] duration For, [DataId(Number: 3)] longtimestamp Until, [DataId(Number: 4)] List<longduration> Each)
data Kinds([DataId(Number: 1)] List<sbyte> Small, [DataId(Number: 2)] List<decimal> Money, [DataId(Number: 3)] float Part, [DataId(Number: 4)] List<char> Marks)

// each byte of the value's bytes holds other numbers one after another, each goes, one is put in, and the bytes end at each place: a read gives a value,
// which writes and reads again as itself, or says what is wrong at a place that the bytes have, and it does both
void Try<T>(string name, T value) {
    good = Binary.Write(value)
    mut tried = List<Bytes>()
    for at in 0..<good.Count {
        for other in [0, 1, 7, 127, 128, 255] {
            mut changed = good
            changed[at] = byte(other)
            tried.Add(changed)
        }

        mut less = good
        less.RemoveAt(at)
        tried.Add(less)
        mut more = good
        more.Insert(at, 255)
        tried.Add(more)
        tried.Add(good[0..<at])
    }

    mut values = 0
    mut alike = 0
    mut wrong = 0
    mut inside = 0
    for bytes in tried {
        match Binary.Read<T>(bytes) {
            T read => {
                values = values + 1
                alike = alike + (Same<T>(Binary.Write(read)) ? 1 : 0)
            }
            BinaryError e => {
                wrong = wrong + 1
                inside = inside + (e.At >= 0 && e.At <= bytes.Count && e.Path.StartsWith("$") ? 1 : 0)
            }
            Invalid => wrong = wrong + 1
        }
    }

    print("{name}: {values > 0} {values == alike} {wrong > 0} {wrong == inside}")
}

bool Same<T>(Bytes written) {
    match Binary.Read<T>(written) {
        T read => return Binary.Write(read) == written
        else => return false
    }
}

Payment card = Card("ann", 'é')
Try("order", Order(300, Plan.Pro, [Line("tea", 2.25m), Line("cup", 3m, false)], card, Marks.New | Marks.Sold))
mut counts = Map<string, int>()
counts["a"] = 1
Try("tree", Tree("root", [Tree("leaf", [], counts), Tree("twig", [], Map<string, int>())], Map<string, int>()))
start = timestamp.FromUnixSeconds(1)
Try("times", Times(start, 5ms, start, [3s, -1ms]))
Try("kinds", Kinds([sbyte(-1), sbyte(5)], [1.10m, -2m], 1.5f, ['é', 'z']))
```

Case: [hashing/binary-field-of-the-body.kz](../corpus/hashing/binary-field-of-the-body.kz)
```kurz
data Order([DataId(Number: 1)] int Id) {
    mut int seen = 0
}

// `seen` is no field of the constructor, so that a read would give an order back without it
print(Binary.Write(Order(7)))
```

Case: [hashing/binary-union-at-a-field.kz](../corpus/hashing/binary-union-at-a-field.kz)
```kurz
data Card([DataId(Number: 1)] string Digits)
data Invoice([DataId(Number: 1)] long Due)
data Order([DataId(Number: 1)] Card | Invoice Paid)

// a case has its number in the declaration of its union: `union Payment([DataId(Number: 1)] Card, [DataId(Number: 2)] Invoice)`
print(Binary.Write(Order(Card("12"))))
```

Case: [hashing/binary-kind-not-written.kz](../corpus/hashing/binary-kind-not-written.kz)
```kurz
class Door {
    pub mut int Opened = 0
}

data House([DataId(Number: 1)] Door Front)

print(Binary.Write(House(Door())))
```

Case: [hashing/binary-enum-without-number.kz](../corpus/hashing/binary-enum-without-number.kz)
```kurz
enum Plan { Free, Pro }

data Order([DataId(Number: 1)] Plan Plan)

print(Binary.Write(Order(Plan.Pro)))
```

Case: [hashing/binary-enum-data-id.kz](../corpus/hashing/binary-enum-data-id.kz)
```kurz
enum State {
    Open = 1,
    [DataId(Number: 7)] Closed = 2 // the bytes hold the 2 of the declaration
}

print(Hex.Encode(Binary.Write(State.Closed)))
```

Case: [hashing/binary-secret.kz](../corpus/hashing/binary-secret.kz)
```kurz
data Login([DataId(Number: 1)] string Name, [DataId(Number: 2)] Secret<string> Password)

print(Binary.Write(Login("ann", Secret("blue"))).Count)
```

Case: [hashing/binary-128-levels.kz](../corpus/hashing/binary-128-levels.kz)
```kurz
data Nested([DataId(Number: 1)] string Name, [DataId(Number: 2)] long Id, [DataId(Number: 3)] decimal Price, [DataId(Number: 4)] string? Note,
    [DataId(Number: 5)] List<string> Tags, [DataId(Number: 6)] List<int> Counts, [DataId(Number: 7)] double Weight, [DataId(Number: 8)] List<Nested> Inside)

// 128 levels at most, and here 64 lists and 64 `data` values stand inside one another
Nested Deep(int levels) {
    mut nested = Nested("a", 1, 2.5m, null, ["b"], [1, 2], 0.5, [])
    for i in 0..<levels {
        nested = nested with { Id = i, Inside = [nested] }
    }

    return nested
}

// an actor has a stack of 2 MiB (U1)
actor Keeper {
    pub bool Keeps(int levels) {
        value = Deep(levels)
        return match Binary.Read<Nested>(Binary.Write(value)) {
            Nested read => read == value
            BinaryError => false
            Invalid => false
        }
    }
}

keeper = spawn Keeper()
print(keeper.Keeps(63))
```

Case: [hashing/binary-untyped.kz](../corpus/hashing/binary-untyped.kz)
```kurz
match Binary.Read(Bytes()) {
    else => print("which type?")
}
```

Case: [hashing/binary-redeclared.kz](../corpus/hashing/binary-redeclared.kz)
```kurz
data BinaryError(string Text)

print(1)
```

// Remove only the local PDB path from a validated, unsigned Release DLL.
const fs = require("node:fs");
const [source, target] = process.argv.slice(2);
if (!source || !target) throw new Error("Usage: node SanitizeCodeView.cjs INPUT.dll OUTPUT.dll");
const original = fs.readFileSync(source);
const result = Buffer.from(original);
const pe = original.readUInt32LE(0x3c);
if (original.readUInt32LE(pe) !== 0x4550) throw new Error("Invalid PE signature");
const optional = pe + 24;
const magic = original.readUInt16LE(optional);
if (magic !== 0x10b && magic !== 0x20b) throw new Error("Invalid PE format");
const directories = optional + (magic === 0x10b ? 96 : 112);
if (original.readUInt32LE(directories + 4 * 8 + 4)) throw new Error("Signed PE");
const count = original.readUInt16LE(pe + 6);
const sections = optional + original.readUInt16LE(pe + 20);
function offset(rva) {
  for (let i = 0; i < count; i++) {
    const sec = sections + i * 40;
    const delta = rva - original.readUInt32LE(sec + 12);
    if (delta >= 0 && delta < original.readUInt32LE(sec + 16)) {
      return original.readUInt32LE(sec + 20) + delta;
    }
  }
  throw new Error("Debug RVA is outside PE sections");
}
const directory = offset(original.readUInt32LE(directories + 6 * 8));
const length = original.readUInt32LE(directories + 6 * 8 + 4);
if (length % 28 || directory + length > original.length) throw new Error("Invalid debug directory");
const ranges = [];
for (let row = directory; row < directory + length; row += 28) {
  if (original.readUInt32LE(row + 12) !== 2) continue;
  const start = original.readUInt32LE(row + 24);
  const end = start + original.readUInt32LE(row + 16);
  const pathStart = start + 24;
  const terminator = original.indexOf(0, pathStart);
  if (end > original.length || terminator < pathStart || terminator >= end ||
      original.toString("ascii", start, start + 4) !== "RSDS") throw new Error("Invalid CodeView record");
  const basename = original.toString("utf8", pathStart, terminator).split(/[\\/]/).at(-1);
  if (basename !== "WinxControlOverhaul.pdb") throw new Error("Unexpected PDB filename");
  result.fill(0, pathStart, terminator);
  result.write(basename, pathStart, "ascii");
  ranges.push([pathStart, terminator]);
}
if (ranges.length !== 1) throw new Error("Expected one CodeView record");
const [[start, end]] = ranges;
if (!original.subarray(0, start).equals(result.subarray(0, start)) ||
    !original.subarray(end).equals(result.subarray(end))) throw new Error("Unexpected bytes changed");
fs.writeFileSync(target, result, {flag: "wx"});
console.log("Verified: only the CodeView PDB path bytes differ.");

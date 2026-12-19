// Original arcade-style arrangements, rendered offline for Unity and WebGL.
// Run from the project root with node Tools/Audio/generate_delivery_music.mjs.
import fs from 'node:fs';
import path from 'node:path';

const rate = 22050;
const output = 'Assets/Resources/Music';
fs.mkdirSync(output, { recursive: true });

// MIDI notes, original eight-step motifs and chord movements for each scene.
const themes = [
  { name: 'Menu', bpm: 108, bars: 16, root: 60, chords: [0, 5, 9, 7], motif: [4, 7, 12, 11, 9, 7, 4, 2], tone: 'bell' },
  { name: 'Cafe', bpm: 112, bars: 8, root: 62, chords: [0, 9, 2, 7], motif: [4, 9, 7, 4, 2, 7, 11, 9], tone: 'bell' },
  { name: 'Pickup', bpm: 154, bars: 16, root: 57, chords: [0, 5, 3, 7], motif: [0, 7, 10, 12, 7, 5, 3, 7], tone: 'pulse', minor: true },
  { name: 'Road1', bpm: 148, bars: 16, root: 60, chords: [0, 7, 9, 5], motif: [7, 9, 12, 7, 4, 5, 9, 11], tone: 'pulse' },
  { name: 'Gate', bpm: 172, bars: 8, root: 50, chords: [0, 3, 5, 7], motif: [0, 12, 7, 10, 5, 12, 3, 7], tone: 'pulse', minor: true },
  { name: 'Bridge', bpm: 134, bars: 16, root: 65, chords: [0, 9, 5, 7], motif: [7, 4, 9, 12, 11, 7, 2, 4], tone: 'bell' },
  { name: 'Graduate', bpm: 94, bars: 8, root: 55, chords: [0, 5, 2, 7], motif: [0, 7, 3, 10, 7, 2, 8, 5], tone: 'pluck', minor: true },
  { name: 'Road3', bpm: 160, bars: 16, root: 62, chords: [0, 5, 8, 7], motif: [12, 7, 10, 14, 12, 15, 7, 10], tone: 'pulse', minor: true },
  { name: 'Frog', bpm: 100, bars: 8, root: 60, chords: [0, 5, 2, 7], motif: [0, 7, 4, 12, 9, 5, 2, 7], tone: 'pluck' },
  { name: 'Failed', bpm: 82, bars: 4, root: 57, chords: [0, 5, 3, 7], motif: [12, 10, 7, 5, 3, 2, 0, -5], tone: 'bell', minor: true },
];

function render(theme) {
  const beat = 60 / theme.bpm;
  const seconds = beat * 4 * theme.bars;
  const samples = new Float32Array(Math.round(seconds * rate));
  let seed = 4319;
  const noise = () => {
    seed ^= seed << 13; seed ^= seed >>> 17; seed ^= seed << 5;
    return (seed >>> 0) / 2147483648 - 1;
  };
  function add(start, duration, sound) {
    const first = Math.round(start * rate);
    const count = Math.round(duration * rate);
    for (let i = 0; i < count; i++) {
      // Wrap instrument tails into the loop's beginning for seamless playback.
      samples[(first + i) % samples.length] += sound(i / rate, i / count);
    }
  }
  function note(start, duration, midi, gain, timbre) {
    const hz = 440 * 2 ** ((midi - 69) / 12);
    add(start, duration, (t, u) => {
      const p = 2 * Math.PI * hz * t;
      const attack = Math.min(1, t / .008);
      const release = Math.min(1, (duration - t) / .03);
      let wave;
      if (timbre === 'pulse') wave = (Math.sin(p) + .25 * Math.sin(3 * p) + .10 * Math.sin(5 * p)) * .72;
      else if (timbre === 'bass') wave = Math.sin(p) + .17 * Math.sin(2 * p);
      else if (timbre === 'pluck') wave = Math.sin(p + 1.4 * Math.sin(2 * p) * Math.exp(-t * 12));
      else wave = Math.sin(p) + .28 * Math.sin(2 * p) * Math.exp(-t * 8);
      const decay = timbre === 'bass' ? .8 : Math.exp(-u * 2.8);
      return wave * attack * release * decay * gain;
    });
  }
  for (let bar = 0; bar < theme.bars; bar++) {
    const chord = theme.chords[Math.floor(bar / 2) % theme.chords.length];
    const third = theme.minor ? 3 : 4;
    const tones = [0, third, 7, 12];
    for (let step = 0; step < 8; step++) {
      const start = (bar * 4 + step / 2) * beat;
      const variation = bar % 4 === 3 && step > 5 ? -2 : 0;
      const melody = theme.root + 12 + theme.motif[(step + (bar % 2) * 2) % 8] + variation;
      if (!(bar % 4 === 1 && step === 7)) note(start, beat * .46, melody, .14, theme.tone);
      note(start, beat * .41, theme.root + chord + tones[(step + bar) % 4], .055, 'bell');
      if (step % 2 === 0) note(start, beat * .75, theme.root - 12 + chord + (step === 4 ? 7 : 0), .18, 'bass');
      if (theme.name !== 'Failed') {
        add(start, .045, t => noise() * Math.exp(-t * 105) * (step % 2 ? .055 : .035));
        if (step % 4 === 0) add(start, .22, t => Math.sin(2 * Math.PI * (45 * t + .8 * (1 - Math.exp(-t * 35)))) * Math.exp(-t * 22) * .27);
        if (step % 4 === 2) add(start, .13, t => (noise() * .12 + Math.sin(2 * Math.PI * 185 * t) * .055) * Math.exp(-t * 35));
      }
    }
  }
  let peak = 0;
  let energy = 0;
  for (const sample of samples) { peak = Math.max(peak, Math.abs(sample)); energy += sample * sample; }
  const gain = Math.min(.88 / peak, .17 / Math.sqrt(energy / samples.length));
  const wav = Buffer.alloc(44 + samples.length * 2);
  wav.write('RIFF', 0); wav.writeUInt32LE(wav.length - 8, 4); wav.write('WAVEfmt ', 8);
  wav.writeUInt32LE(16, 16); wav.writeUInt16LE(1, 20); wav.writeUInt16LE(1, 22);
  wav.writeUInt32LE(rate, 24); wav.writeUInt32LE(rate * 2, 28);
  wav.writeUInt16LE(2, 32); wav.writeUInt16LE(16, 34); wav.write('data', 36);
  wav.writeUInt32LE(samples.length * 2, 40);
  for (let i = 0; i < samples.length; i++) wav.writeInt16LE(Math.round(samples[i] * gain * 32767), 44 + i * 2);
  fs.writeFileSync(path.join(output, theme.name + '.wav'), wav);
  console.log(`${theme.name}: ${seconds.toFixed(1)} seconds, ${theme.bpm} BPM, peak ${(peak * gain).toFixed(2)}`);
}

for (const theme of themes) render(theme);

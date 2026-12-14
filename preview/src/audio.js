export class SynthAudio {
  constructor() {
    this.context = null;
    this.master = null;
    this.volume = .65;
    this.beamNodes = null;
    this.windNodes = null;
    this.ambience = null;
  }
  init() {
    if (this.context) { this.context.resume(); return; }
    const AudioContext = window.AudioContext || window.webkitAudioContext;
    if (!AudioContext) return;
    this.context = new AudioContext();
    this.master = this.context.createGain();
    this.master.gain.value = this.volume;
    this.master.connect(this.context.destination);
    this.startAmbience();
  }
  setVolume(value) {
    this.volume = Number(value);
    if (this.master && this.context) this.master.gain.setTargetAtTime(this.volume, this.context.currentTime, .04);
  }
  tone(frequency, endFrequency, duration, { type = 'sine', gain = .18, delay = 0 } = {}) {
    if (!this.context || !this.master) return;
    const now = this.context.currentTime + delay;
    const oscillator = this.context.createOscillator();
    const envelope = this.context.createGain();
    oscillator.type = type;
    oscillator.frequency.setValueAtTime(Math.max(20, frequency), now);
    oscillator.frequency.exponentialRampToValueAtTime(Math.max(20, endFrequency), now + duration);
    envelope.gain.setValueAtTime(.0001, now);
    envelope.gain.exponentialRampToValueAtTime(Math.max(.0002, gain), now + Math.min(.025, duration * .2));
    envelope.gain.exponentialRampToValueAtTime(.0001, now + duration);
    oscillator.connect(envelope).connect(this.master);
    oscillator.start(now); oscillator.stop(now + duration + .02);
  }
  noise(duration, { gain = .12, frequency = 1200, delay = 0 } = {}) {
    if (!this.context || !this.master) return;
    const sampleRate = this.context.sampleRate;
    const buffer = this.context.createBuffer(1, Math.ceil(sampleRate * duration), sampleRate);
    const channel = buffer.getChannelData(0);
    for (let i = 0; i < channel.length; i++) channel[i] = (Math.random() * 2 - 1) * (1 - i / channel.length);
    const source = this.context.createBufferSource(); source.buffer = buffer;
    const filter = this.context.createBiquadFilter(); filter.type = 'bandpass'; filter.frequency.value = frequency; filter.Q.value = .7;
    const envelope = this.context.createGain(); envelope.gain.value = gain;
    source.connect(filter).connect(envelope).connect(this.master);
    source.start(this.context.currentTime + delay);
  }
  play(name, scale = 1) {
    if (!this.context) return;
    const g = .16 * scale;
    switch (name) {
      case 'transform':
        [220, 330, 495, 740].forEach((f, i) => this.tone(f, f * 2.1, .32, { type: 'sawtooth', gain: g * .55, delay: i * .065 }));
        this.noise(.42, { gain: g * .6, frequency: 2400 });
        break;
      case 'melee': this.noise(.13, { gain: g * 1.3, frequency: 450 }); this.tone(130, 55, .12, { gain: g }); break;
      case 'hit': this.noise(.11, { gain: g, frequency: 900 }); this.tone(190, 80, .09, { type: 'square', gain: g * .35 }); break;
      case 'spit': this.tone(520, 145, .24, { type: 'sawtooth', gain: g * .55 }); break;
      case 'absorb': this.tone(360, 920, .22, { type: 'sine', gain: g * .75 }); this.tone(540, 1280, .18, { gain: g * .35, delay: .03 }); break;
      case 'step': this.noise(.055, { gain: g * .24, frequency: 280 }); break;
      case 'ui': this.tone(540, 720, .08, { gain: g * .45 }); break;
      case 'complete': [262, 330, 392, 523, 659].forEach((f, i) => this.tone(f, f, .5, { type: 'triangle', gain: g * .7, delay: i * .12 })); break;
      case 'fail': this.tone(260, 65, .85, { type: 'sawtooth', gain: g * .55 }); break;
      default: break;
    }
  }
  setBeam(active) {
    if (!this.context || !this.master) return;
    if (active && !this.beamNodes) {
      const oscillator = this.context.createOscillator(), overtone = this.context.createOscillator();
      const gain = this.context.createGain(); gain.gain.value = .0001;
      oscillator.type = 'sawtooth'; oscillator.frequency.value = 92;
      overtone.type = 'sine'; overtone.frequency.value = 510;
      oscillator.connect(gain); overtone.connect(gain); gain.connect(this.master);
      oscillator.start(); overtone.start();
      gain.gain.setTargetAtTime(.055, this.context.currentTime, .035);
      this.beamNodes = { oscillator, overtone, gain };
    } else if (!active && this.beamNodes) {
      const nodes = this.beamNodes; this.beamNodes = null;
      nodes.gain.gain.setTargetAtTime(.0001, this.context.currentTime, .03);
      setTimeout(() => { try { nodes.oscillator.stop(); nodes.overtone.stop(); } catch {} }, 180);
    }
  }
  setFlight(active) {
    if (!this.context || !this.master) return;
    if (active && !this.windNodes) {
      const length = this.context.sampleRate * 2;
      const buffer = this.context.createBuffer(1, length, this.context.sampleRate);
      const data = buffer.getChannelData(0);
      let last = 0;
      for (let i = 0; i < length; i++) { last = last * .96 + (Math.random() * 2 - 1) * .04; data[i] = last; }
      const source = this.context.createBufferSource(); source.buffer = buffer; source.loop = true;
      const filter = this.context.createBiquadFilter(); filter.type = 'highpass'; filter.frequency.value = 260;
      const gain = this.context.createGain(); gain.gain.value = .0001;
      source.connect(filter).connect(gain).connect(this.master); source.start();
      gain.gain.setTargetAtTime(.22, this.context.currentTime, .15);
      this.windNodes = { source, gain };
    } else if (!active && this.windNodes) {
      const nodes = this.windNodes; this.windNodes = null;
      nodes.gain.gain.setTargetAtTime(.0001, this.context.currentTime, .08);
      setTimeout(() => { try { nodes.source.stop(); } catch {} }, 350);
    }
  }
  startAmbience() {
    const frequencies = [55, 82.41, 110];
    const nodes = frequencies.map((frequency, index) => {
      const oscillator = this.context.createOscillator(); oscillator.type = 'sine'; oscillator.frequency.value = frequency;
      const gain = this.context.createGain(); gain.gain.value = index === 0 ? .012 : .005;
      oscillator.connect(gain).connect(this.master); oscillator.start(); return oscillator;
    });
    this.ambience = nodes;
  }
  stopActive() { this.setBeam(false); this.setFlight(false); }
}

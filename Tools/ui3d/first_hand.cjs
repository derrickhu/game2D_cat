// Original tutorial glove. Run from the repository root with sharp installed.
// The fingertip is at (82, 32). The in-game pointer pivots here as it taps.
const sharp = require('sharp');
const art = `<svg xmlns="http://www.w3.org/2000/svg" width="216" height="256" viewBox="0 0 216 256">
<defs>
  <linearGradient id="silk" x1=".1" y1=".2" x2=".6" y2="1">
    <stop stop-color="#fff"/><stop offset=".58" stop-color="#fff6df"/><stop offset=".91" stop-color="#ffcaa7"/><stop offset="1" stop-color="#f49271"/>
  </linearGradient>
  <linearGradient id="ribbon" x2="0" y2="1">
    <stop stop-color="#adfff3"/><stop offset=".45" stop-color="#28d9c4"/><stop offset="1" stop-color="#007a98"/>
  </linearGradient>
  <radialGradient id="gold" cx=".34" cy=".21" r=".81"><stop stop-color="#fff9b0"/><stop offset=".54" stop-color="#ffc239"/><stop offset="1" stop-color="#ed6513"/></radialGradient>
  <path id="glove" d="M76 202 C72 179 53 169 25 127 C12 105 32 90 49 102 L66 117 L63 54 C62 25 101 22 102 52 L104 87 Q116 69 137 87 Q155 80 169 100 Q199 99 198 129 C198 165 179 176 176 206Z"/>
</defs>
<g stroke-linejoin="round" stroke-linecap="round">
  <use href="#glove" transform="translate(0 6)" fill="#61354c" stroke="#61354c" stroke-width="12" opacity=".52"/>
  <use href="#glove" fill="url(#silk)" stroke="#803b41" stroke-width="8"/>
  <path d="M72 109L69 53Q70 38 84 39 M32 115Q37 108 49 117 M111 91Q119 83 127 90 M145 97Q151 92 159 100" fill="none" stroke="#fff" stroke-width="7"/>
  <path d="M104 86L105 111 M136 88L137 114 M169 100L168 121 M65 117L68 136" fill="none" stroke="#b46455" stroke-width="5"/>
  <rect x="60" y="193" width="132" height="47" rx="22" fill="#61354c" opacity=".6"/>
  <rect x="60" y="188" width="132" height="46" rx="21" fill="url(#ribbon)" stroke="#56384c" stroke-width="8"/>
  <path d="M74 203 Q78 197 90 198 H141" fill="none" stroke="#eafffc" stroke-width="6"/>
  <circle cx="163" cy="210" r="17" fill="url(#gold)" stroke="#90503a" stroke-width="4"/>
  <path d="M158 205L168 215 M168 205L158 215" stroke="#ab5325" stroke-width="4"/>
  <path d="M42 47L25 38 M51 27L40 12 M114 25L127 11 M122 44L142 35" fill="none" stroke="#a94d29" stroke-width="12"/>
  <path d="M42 46L25 37 M51 26L40 11 M114 24L127 10 M122 43L142 34" fill="none" stroke="#ffe672" stroke-width="7"/>
</g></svg>`;
sharp(Buffer.from(art), {density: 216}).resize(216).png().toFile('Assets/DressSort/AtlasSources/Ui3D/first_hand.png');

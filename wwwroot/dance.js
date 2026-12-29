/* Palco em pixel art. A sala compartilha os instantes dos passos, sem enviar quadros. */
function initDance() {
  const stage = $('#dance-floor');
  const ctx = stage.querySelector('canvas').getContext('2d');
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  // Ordem dos canais compartilhados. Os cinco músicos originais mantêm seus índices.
  const [left, robot, frog, ladybug, cat, rabbit, penguin, monster, right] = stage.querySelectorAll('button');
  const buttons = [robot, frog, cat, rabbit, penguin, ladybug, monster, left, right];
  const lineup = [0,1,5,2,3,4,6];
  let booing = false;
  const dancers = [];
  let pending = 0, timer, frame, lastDraw = 0;

  // Um bit por alvo para preservar toques em personagens diferentes no mesmo lote.
  function send() {
    timer = null;
    const mask = pending;
    pending = 0;
    if (!mask || stage.hidden || !roomCode || conn?.state !== 'Connected') return;
    conn.invoke('Dance', mask).catch(() => { /* Não repetir cliques após uma reconexão. */ });
    timer = setTimeout(send, 220);
  }

  buttons.forEach((button, index) => {
    button.onclick = () => {
      if (stage.hidden) return;
      const now = performance.now(), dancer = dancers[index];
      if (!(dancer.end > now)) dancer.start = now;
      dancer.local = now;
      dancer.end = now + 1900;
      pending |= 1 << index;
      if (!timer) send();
      refresh();
    };
  });

  function receive(code, pulses) {
    if (stage.hidden || code !== roomCode || !pulses?.length) return;
    const now = performance.now();
    for (const pulse of pulses) {
      const dancer = dancers[pulse.index];
      if (!dancer || pulse.revision <= dancer.revision) continue;
      dancer.revision = pulse.revision;
      dancer.start = now - pulse.elapsedMs;
      dancer.end = now + pulse.remainingMs;
      if (pulse.onlySender !== myId) dancer.remote = now;
    }
    refresh();
  }

  const ink = '#140f2b', cream = '#fff4dc', gold = '#ffda61', pink = '#ff72b9';
  const colors = ['#61dcff', '#9bee73', '#ffad47', '#f68ad6', '#a192ff', '#ff637a', '#eda869'];
  const palette = {
    x: ink, w: cream, y: gold, p: pink, m: '#61ffdb', v: '#996bff', b: '#4b47ae',
    o: '#ff9744', c: '#62dcff', g: '#8fe365', l: '#d8ff94', r: '#fc6171', t: '#265285',
    f: '#ae6236', h: '#f2b476', d: '#68351f'
  };
  const faces = [
    [
      '       yy       ',
      '       xx       ',
      '   xxxxxxxxxx   ',
      '  xwwwwwwwwccx  ',
      '  xccccccccccx  ',
      'xxxxttttttttxxxx',
      'xvxtxxxxxxxxxtvx',
      'xbxtxmmxxmmxxtbx',
      'xbxtxmmxxmmxxtbx',
      'xvxtxxxxxxxxxtvx',
      'xxxccttttttccxxx',
      '  xccccwcccccx  ',
      '   xxxxxxxxxx   '
    ], [
      '  xxxx    xxxx  ',
      ' xgllgx  xgllgx ',
      ' xgwwgxxxxgwwgx ',
      ' xgwxxggggxxwgx ',
      ' xgwxxggggxxwgx ',
      'xggggggggggggggx',
      'xgppggggggggppgx',
      'xgggxxxxxxxxgggx',
      ' xlllxrrrrxlllx ',
      '  xlllxxxxlllx  ',
      '   xxxxxxxxxx   '
    ], [
      ' xx          xx ',
      ' xyxx xxxxxxxyx ',
      ' xopyxmmmmxypox ',
      ' xopoyxxxxyopox ',
      ' xoyyyyyyyyyyox ',
      ' xoyyoyoyoyyyox ',
      'xxoyyyyyyyyyyoxx',
      'xvxyyyyyyyyyyxvx',
      'xbxyxxxwwxxxyxbx',
      'xmxyyxwwwwxyyxmx',
      'xvxppwwxxwwppxvx',
      'xxxywwwxxwwwyxxx',
      '  xoyxxwwxxyox  ',
      '   xoywwwwyox   ',
      '    xxxxxxxx    '
    ], [
      '    xxxxxxxx    ',
      '  xxwwwwwwwwxx  ',
      ' xwwwwwwwwwwwwx ',
      ' xwwwwwwwwwwwwx ',
      'xwwwxxwwwwxxwwwx',
      'xwwwxxwwwwxxwwwx',
      'xwppwwwppwwwppwx',
      'xwwwwwwxxwwwwwwx',
      ' xwwwxxwwxxwwwx ',
      '  xxwwwwwwwwxx  ',
      '    xxxxxxxx    '
    ], [
      '     xxxxxx     ',
      '   xxttttttxx   ',
      '  xttccccctttx  ',
      ' xttttttttttttx ',
      ' xtwwwwttwwwwtx ',
      'xxxxxxxxxxxxxxxx',
      'xtxxcxxxxxxcxxxt',
      ' xtxxxxxoxxxxxtx',
      ' xtwwwoyyowwwtx ',
      ' xtwwwwowwwwwtx ',
      '  xtwwwwwwwwtx  ',
      '   xxxxxxxxxx   '
    ], [
      ' xx          xx ',
      '   x        x   ',
      '    xxxxxxxx    ',
      '  xxrrxxxxrrxx  ',
      ' xrrxrrrrrrxrrx ',
      'xrrxxxxxxxxxxrrx',
      'xrxwwwwwwwwwwxrx',
      'xxxwwxxwwxxwwxxx',
      'xrxwwxxwwxxwwxrx',
      'xrxppwwwwwwppxrx',
      ' xxwwwxxxxwwwxx ',
      '  xxxwwwwwwxxx  ',
      '     xxxxxx     '
    ], [
      '   x  xx   x    ',
      ' x xfxhfxxxfx x ',
      ' xffhfffhfffhfx ',
      'xxffffffffffffxx',
      ' xffwwwwwwwwffx ',
      'xffwwxxwwxxwwffx',
      ' xffwxxwwxxwffx ',
      'xfffwwwoowwwfffx',
      ' xfffxxxxxxfffx ',
      'xdfffxwxxwxfffdx',
      ' xdffhfddfhffdx ',
      'xfdxfdffffdxfdfx',
      ' xx xdxffxdx xx ',
      '     x xx x     '
    ]
  ];
  function rect(x, y, w, h, color) {
    ctx.fillStyle = color;
    ctx.fillRect(Math.round(x), Math.round(y), w, h);
  }
  function sprite(rows, x, y) {
    rows.forEach((row, j) => {
      for (let i = 0; i < row.length; i++) if (palette[row[i]]) rect(x+i, y+j, 1, 1, palette[row[i]]);
    });
  }
  function limb(x, y, endX, endY, color) {
    const steps = Math.max(1, Math.ceil(Math.hypot(endX-x, endY-y)));
    for (const size of [5, 3]) {
      for (let i = 0; i <= steps; i++) {
        const r = (size - 1) / 2;
        rect(x + (endX-x)*i/steps-r, y + (endY-y)*i/steps-r, size, size, size === 5 ? ink : color);
      }
    }
  }

  function scenery() {
    const sky = ctx.createLinearGradient(0, 0, 0, 45);
    sky.addColorStop(0, '#100d25');
    sky.addColorStop(.7, booing ? '#651d39' : '#392058');
    sky.addColorStop(1, booing ? '#ff5138' : '#874497');
    rect(0,0,280,45,sky);
    for (let i = 0; i < 86; i++) rect(i*43%280, 6+i*i*7%29, 1, 1, i%3 ? '#614680' : '#c4b1ff');
    // Silhueta da cidade e piso em perspectiva.
    for (let i = 0; i < 56; i++) {
      const y = 27 + (i*7 + i*i)%12;
      rect(i*5,y,5,45-y,'#211936');
      for (let j=y+2; j<42; j+=3) rect(i*5+1,j,2,1,j%3 ? '#503675' : '#895caa');
    }
    rect(0,42,280,14,'#201937');
    for (let y=0; y<12; y++) {
      for (let col=-14; col<=14; col++) rect(140 + col*(10+y*.5),42+y,1,1,'#4e3876');
    }
    for (const y of [42,45,49,54]) rect(0,y,280,1,'#674396');
    rect(0,55,280,1,'#be71f3');
    // Pontes de luz e caixas de som nas duas laterais.
    for (let i=0; i<280; i+=6) {
      for (let j=0; j<4; j++) rect(i+j, i%12 ? j : 3-j, 1,1,'#574a77');
    }
    for (const y of [0,4]) rect(0,y,280,1,'#4c4369');
  }

  function speaker(index, x, now) {
    const d = dancers[index], active = d.end > now;
    const beat = active && (reduced.matches || Math.sin((now-d.start)/65) > 0);
    const light = booing ? palette.r : index === 7 ? palette.c : pink;
    const rim = active ? light : '#765db9';
    const y = beat && !reduced.matches ? 13 : 15;
    rect(x,y,14,31,ink);
    rect(x+1,y+1,12,29,active ? '#706299' : '#49416a');
    for (const top of [y+3,y+17]) {
      const b = beat ? 1 : 0;
      rect(x+2-b,top-b,10+2*b,11+2*b,ink);
      rect(x+3-b,top+2-b,8+2*b,7+2*b,rim);
      rect(x+4-b,top+1-b,6+2*b,9+2*b,rim);
      rect(x+4,top+2,6,7,'#27213e');
      rect(x+6-b,top+4-b,2+2*b,3+2*b,active ? cream : '#9c8bc8');
      if (beat) for (const side of [-1,1]) {
        rect(x+6+side*9,top+3,2,5,light);
        rect(x+7+side*8,top+1,1,2,cream);
        rect(x+7+side*8,top+8,1,2,cream);
      }
    }
    if (active) {
      rect(x,y-2,14,1,light);
      rect(x-1,46,16,2,light);
    }
    return active;
  }

  const penguinBack = [
    '     xxxxxx     ',
    '   xxttttttxx   ',
    '  xttccccctttx  ',
    ' xttttttttttttx ',
    ' xttttttttttttx ',
    'xxttttttttttttxx',
    'xbxxxxxxxxxxxxbx',
    'xvxttttttttttxvx',
    ' xbttttttttttbx ',
    ' xttttttttttttx ',
    '  xttttttttttx  ',
    '   xxxxxxxxxx   '
  ];
  const guitar = [
    '                    xxx',
    '                  xxyyx',
    '    xxx         xxoyyx ',
    '   xppx       xxwwxx   ',
    ' xxxppxxxx  xxwwxx     ',
    'xppppppppxxxwwxx       ',
    'xpwwwppxxwwwxx         ',
    'xpwwwxxwwwxx           ',
    'xpppppppppx            ',
    ' xppppxxxppx           ',
    '  xxxx   xxx           '
  ];
  function instrument(i,x,y,swing,bounce) {
    if (i===0) {
      for (const side of [-1,1]) limb(x+side*6,y-6,x-side*6,y+1,palette.t);
      rect(x-13,y-10,26,7,ink);
      rect(x-12,y-9,24,5,cream);
      for (let k=0;k<12;k++) {
        const key = x-12+k*2;
        if (k%7!==2 && k%7!==6) rect(key+1,y-9,1,3,ink);
        rect(key+1,y-6,1,2,palette.t);
      }
      for (const side of [-1,1]) {
        const hand = x+side*6+Math.round(swing*3);
        limb(x+side*5,y-12,hand,y-10+side*swing*2,palette.c);
        rect(hand-1,y-7,3,2,side*swing>0 ? pink : palette.m);
      }
    } else if (i===1) {
      for (const side of [-1,1]) {
        const drum=x+side*10;
        rect(drum-1,36,2,10,ink);
        rect(drum-5,36,10,7,ink);
        rect(drum-4,37,8,5,palette.r);
        rect(drum-4,37,8,1,cream);
        const lift=Math.max(0,side*swing);
        limb(x+side*4,y-10,drum,32-lift*6,palette.g);
        for (let j=0;j<8;j++) rect(drum+side*j*.5,32-lift*6+j*(.5-lift),2,2,gold);
      }
      sprite(['   xxxxxxx   ',' xxwwwwwwwxx ',' xwbbbbbbbwx ','xwbbvvvvvbbwx','xwbbvwwwvbbwx','xwbbvwwwvbbwx','xwbbvvvvvbbwx',' xwbbbbbbbwx ',' xxwwwwwwwxx ','   xxxxxxx   '],x-6,37);
    } else if (i===2) {
      const mic=x+4;
      rect(mic, y-12,2,58-y,ink);
      rect(mic, y-12,1,57-y,cream);
      rect(mic-4,46,10,1,ink);
      limb(x+7,y-8,mic,y-11,palette.o);
      sprite([' xxxx ','xwwccx','xccttx','xttttx',' xxxx ','  xx  '],mic-3,y-16);
    } else if (i===3) {
      sprite(guitar,x-10,y-15-Math.round(swing*2));
      rect(x-6,y-9+swing*3,4,3,cream);
      rect(x+7,y-13-swing*2,3,3,cream);
    } else if (i===5) {
      const left=x+10, top=y-13-Math.round(5*swing);
      limb(x+4,y-10,left,top+4,palette.r);
      sprite(['  xxyxx  ',' xywwwyx ','xwxxxxxwx','ywxxxxxwy','xwxxxxxwx',' xywwwyx ','  xxyxx  '],left-4,top);
    } else if (i===6) {
      // Saxofone
      sprite(['xxx         ','  xyx       ','  xyx   xxxxx','  xwx   xyyyx','  xyx    xyx','  xwx    xyx','  xyx   xyyx','  xyyxxxyyx ','   xyyyyyx  ','    xxxxx   '],x-2,y-13+Math.round(bounce*2));
    }
  }

  const junk = [
    ['  xx  ',' xwwxx','xwcwwx','xwwwcx',' xccx ','  xx  '],
    [' xxxxxx ','xwwccwwx','xrrrrrrx','xrrrwwrx','xrrwwrrx','xrwwrrrx','xrrrrrrx','xccccccx',' xxxxxx '],
    ['    xx    ','   xox    ','   xyx    ','   xyx    ','  xyyyxx  ',' xyyxyyyxx','xyyxyxxyyx','xxxxyx xxx','   xxx    ']
  ];
  function throwJunk(i,x,age,side) {
    if (!(age>=0 && age<1450)) return;
    const t = reduced.matches ? 1 : Math.min(1,age/420);
    const left = x+side*(13-9*t);
    const top = 50-25*t-17*Math.sin(Math.PI*t);
    const rows = junk[(i+(side>0?1:0))%junk.length];
    sprite(rows,left-Math.floor(rows[0].length/2),top-Math.floor(rows.length/2));
    if (t===1) {
      const spread = reduced.matches ? 6 : Math.min(10,4+(age-420)/50);
      for (const dx of [-1,1]) for (const dy of [-1,1])
        rect(left+dx*spread,top+dy*spread,2,2,dy<0 ? gold : cream);
    }
  }

  function spotlight(x, color, active) {
    for (let y=7; y<46; y++) {
      const width = 4 + Math.floor((y-7)*.39);
      rect(x-width,y,width*2,1,color+(active ? '45' : '18'));
    }
    rect(x-6,2,12,4,ink); rect(x-5,3,10,2,'#574a77');
    rect(x-4,6,8,2,color);
    rect(x-15,45,30,2,color+(active ? 'a0' : '40'));
    rect(x-10,47,20,1,color);
    rect(x-8,44,16,2,ink);
  }

  function note(x, age, side, color) {
    if (!(age >= 0 && age < 950)) return;
    const h = reduced.matches ? 16 : 23 - age/52;
    const left = x + side*(reduced.matches ? 13 : 13 + Math.sin(age/155)*2);
    rect(left,h,1,6,color); rect(left,h,3,2,color); rect(left-2,h+5,3,2,color);
  }

  function character(i, x, now) {
    const d = dancers[i], active = d.end > now;
    const angry = active && booing;
    spotlight(x, booing ? palette.r : colors[i], active);
    const t = active && !reduced.matches ? (now-d.start)/1000 : 0;
    const fade = t ? Math.min(1, (d.end-now)/300) : 0;
    const phase = t * (angry ? 23 : [12,8,13,10,15,12,9][i]);
    const swing = Math.sin(phase)*fade, bounce = Math.abs(swing);
    const step = Math.round(swing*2);
    const jump = Math.round(bounce * (angry ? 5 : [1,3,2,5,2,6,3][i]));
    const hip = x + (i===4 ? Math.round(5*swing) : step);
    const head = x + (i===4 ? -step : step);
    const y = 44 - jump;
    const coat = [palette.v, gold, palette.m, pink, palette.t, palette.r, palette.f][i];

    if (i===5) {
      for (const side of [-1,1]) {
        const wing = hip+side*7;
        sprite(['  xxxx  ',' xrrrrx ','xrxxrrrx','xrxxrrrx','xrrrrrrx','xrrrxxrx','xrrrxxrx',' xrrrrx ','  xxxx  '],wing-4,y-13);
      }
    }
    if (i===2) {
      limb(hip+4,y-7,hip+9,y-8,palette.o);
      limb(hip+9,y-8,hip+11,y-13-swing*3,cream);
    }
    for (const side of [-1,1]) {
      const kick = Math.round(Math.max(0,side*swing) * (i===3 ? 6 : 2));
      const foot = x+(i===4 ? 0 : step)+side*(5+kick);
      limb(hip+side*2,y-7,foot,y-2-kick,palette.b);
      rect(foot-3,y-2-kick,7,4,ink);
      rect(foot-2,y-1-kick,5,2,i===4 ? gold : cream);

      if (!angry && [0,1,4,5].includes(i)) continue;
      const arm = angry ? 8+side*swing*6 : i===2 ? Math.max(0,side*swing)*10 : 0;
      const hand = head + side*(9 + Math.round(bounce*2));
      limb(head+side*4,y-11,hand,y-8-arm,coat);
      rect(hand-2,y-10-arm,5,5,ink);
      rect(hand-1,y-9-arm,3,3,i===4 ? palette.t : colors[i]);
    }
    rect(hip-6,y-9,12,5,ink);
    rect(hip-5,y-8,10,3,palette.b);
    limb(hip,y-8,head,y-13,coat);
    rect(head-5,y-13,10,6,coat);
    rect(head-3,y-8,6,1,ink);
    rect(head-1,y-11,2,2,cream);
    const top = y-12-faces[i].length;
    if (i===6) {
      for (const side of [-1,1]) {
        const tuft = head + side*6;
        sprite(['  x  ',' xfx ','xfhfx','xfffx'],tuft-2,top-2);
      }
    }
    if (i===3) {
      for (const side of [-1,1]) {
        const ear = head+side*4;
        limb(ear,top+2,ear+side*2+step,top-6,cream);
        rect(ear+side,top-4,1,5,pink);
      }
    }
    if (i===4 && !angry) {
      sprite(penguinBack,head-8,top);
      // Quadris em contrafase com a cabeça, pés firmes no chão.
      sprite(['   xxxxxxxx   ',' xxttttttttxx ','xtttwwwwwwtttx','xtwwwwwwwwwwtx','xwwwccwwccwwwx','xwwwwwttwwwwwx',' xwwwwttwwwwx ','  xxxx  xxxx  '],hip-7,y-10);
      rect(hip-2,y-11,4,3,ink);
      for (const side of [-1,1]) {
        const hand=head+side*10, lift=y-14+side*swing*5;
        limb(head+side*4,y-11,hand,lift,palette.t);
        rect(hand-1,lift-5,2,6,gold);
        sprite(['  xxx  ',' xrrrx ','xrwrrrx','xyyyyyx','xgggggx',' xgggx ','  xxx  '],hand-3,lift-10);
      }
    } else {
      sprite(faces[i],head-8,top);
      if (!angry) instrument(i,head,y,swing,bounce);
    }
    if (angry) {
      for (const side of [-1,1]) {
        for (let k=0;k<4;k++) rect(head+side*(5-k)-1,top+3+k,3,2,ink);
        rect(head+side*3-1,top+7,2,2,palette.r);
      }
      sprite([' xxxx ','xwwwwx','xrrrrx',' xxxx '],head-3,top+9);
      sprite(['rr rr',' r r ','     ',' r r ','rr rr'],head+8,top-3);
      throwJunk(i,head,now-d.local,-1);
      throwJunk(i,head,now-d.remote,1);
    } else if (active) {
      note(x,now-d.local,-1,gold);
      note(x,now-d.remote,1,pink);
    }
    return active;
  }

  function draw(now) {
    if (now-lastDraw < (reduced.matches ? 150 : 32)) { frame = requestAnimationFrame(draw); return; }
    lastDraw = now;
    scenery();
    const leftActive = speaker(7,4,now);
    const rightActive = speaker(8,262,now);
    let moving = leftActive || rightActive;
    lineup.forEach((id,slot) => {
      if (character(id,38+34*slot,now)) moving = true;
    });
    if (moving) frame = requestAnimationFrame(draw);
  }
  function refresh() {
    cancelAnimationFrame(frame);
    lastDraw = -200;
    if (!stage.hidden) draw(performance.now());
  }
  function setVisible(visible) {
    if (stage.hidden === !visible) return;
    stage.hidden = !visible;
    if (!visible) {
      clearTimeout(timer);
      timer = null;
      pending = 0;
      dancers.forEach((dancer, index) => { dancers[index] = {revision:dancer.revision}; });
    }
    refresh();
  }
  function setBooing(value) {
    if (booing === value) return;
    booing = value;
    stage.setAttribute('aria-label', booing
      ? 'Palco em vaia. Clique em um músico para jogar lixo ou nas caixas para pulsar.'
      : 'Palco da sala. Clique nos músicos ou nas caixas de som.');
    for (const id of lineup) dancers[id].end = 0;
    refresh();
  }
  function clear() {
    setBooing(false);
    clearTimeout(timer);
    timer = null;
    pending = 0;
    buttons.forEach((_,i) => { dancers[i] = {revision:0}; });
    refresh();
  }
  clear();
  return { receive, clear, setBooing, setVisible };
}

(() => {
  if (window.__deckPainel) return;
  const PREFIXO = 'painel:';
  const ORIGEM_COMANDO = 'deck-painel.comando';
  const LIMITE_FILA = 2000;
  const LOTE_POR_CICLO = 200;
  const TIPOS = new Set(['welcome', 'estado', 'batalha', 'topCatch', 'ranking', 'market', 'tetosDoDia']);
  const TIPOS_COMANDO = new Set([
    'hunt.select', 'team.active', 'outland.tier',
    'topcatch.pedir', 'ranking.pedir', 'market.listar', 'market.historicoGlobal',
    'passe.resgatar', 'prey.roletar', 'prey.escolher',
    'market.anuncio', 'market.historicoCompras', 'market.comprar',
    'shop.autoVendaDepot', 'wiki.economia',
  ]);
  const PREFIXO_IGNORADO = /^\{\s*"t"\s*:\s*"(campo|chat|pong|vivo|praca\.salas)"/;
  const SENSIVEIS = /^(token|tokens?Sessao|email|e-?mail|senha|password|cpf|carteira|wallet|endereco|enderecoSolana|ip|dispositivo|idDispositivo|cookie|segredo|secret)$/i;
  const parse = JSON.parse.bind(JSON);
  const stringify = JSON.stringify.bind(JSON);
  const stats = { recebidas: 0, publicadas: 0, descartadas: 0, erros: 0 };
  const fila = [];
  let agendado = false;
  let socket = null;

  const webview = window.chrome && window.chrome.webview;
  if (!webview) return;

  const publicar = (tipo, dados, recebidoEm) => {
    try {
      webview.postMessage(PREFIXO + stringify({ tipo, recebidoEm: recebidoEm ?? Date.now(), dados }));
    } catch {
      stats.erros++;
    }
  };

  const limpar = (valor, profundidade) => {
    if (profundidade > 12 || valor === null || typeof valor !== 'object') return valor;
    if (Array.isArray(valor)) return valor.map((v) => limpar(v, profundidade + 1));
    const saida = {};
    for (const chave of Object.keys(valor)) {
      if (SENSIVEIS.test(chave)) continue;
      saida[chave] = limpar(valor[chave], profundidade + 1);
    }
    return saida;
  };

  const processar = () => {
    agendado = false;
    const lote = fila.splice(0, LOTE_POR_CICLO);
    for (const { bruto, em } of lote) {
      try {
        if (PREFIXO_IGNORADO.test(bruto)) continue;
        const msg = parse(bruto);
        if (!msg || typeof msg !== 'object') continue;
        if (typeof msg.t !== 'string' || !TIPOS.has(msg.t)) continue;
        publicar('mensagem', limpar(msg, 0), em);
        stats.publicadas++;
      } catch {
        stats.erros++;
      }
    }
    if (fila.length > 0) agendar();
  };

  const agendar = () => {
    if (agendado) return;
    agendado = true;
    setTimeout(processar, 0);
  };

  const enfileirar = (bruto) => {
    stats.recebidas++;
    if (fila.length >= LIMITE_FILA) {
      fila.shift();
      stats.descartadas++;
    }
    fila.push({ bruto, em: Date.now() });
    agendar();
  };

  const acompanhar = (ws) => {
    socket = ws;
    const avisarConexao = (aberta, nova = false) => {
      if (socket === ws) publicar('conexao', { aberta, nova });
    };
    ws.addEventListener('open', () => avisarConexao(true, true));
    ws.addEventListener('close', () => avisarConexao(false));
    ws.addEventListener('error', () => avisarConexao(false));
    ws.addEventListener('message', (ev) => {
      if (typeof ev.data === 'string') enfileirar(ev.data);
    });
  };

  const Native = window.WebSocket;
  if (typeof Native === 'function') {
    window.WebSocket = new Proxy(Native, {
      construct(target, args, newTarget) {
        const ws = Reflect.construct(target, args, newTarget);
        try {
          if (new URL(String(args[0]), location.href).host === location.host) acompanhar(ws);
        } catch {
          stats.erros++;
        }
        return ws;
      },
    });
  }

  const responder = (id, t, enviado, motivo) =>
    publicar('resultadoComando', motivo ? { id, t, enviado, motivo } : { id, t, enviado });

  webview.addEventListener('message', (ev) => {
    try {
      const env = ev.data;
      if (!env || typeof env !== 'object' || env.origem !== ORIGEM_COMANDO) return;
      const id = env.id;
      if (!Number.isInteger(id) || id < 0) return;
      const comando = env.comando;
      const t = comando && typeof comando.t === 'string' ? comando.t.slice(0, 40) : '?';
      if (!TIPOS_COMANDO.has(t)) return responder(id, t, false, 'invalido');
      if (!socket || socket.readyState !== 1) return responder(id, t, false, 'sem-conexao');
      try {
        socket.send(stringify(comando));
      } catch {
        return responder(id, t, false, 'erro');
      }
      responder(id, t, true);
    } catch {
      stats.erros++;
    }
  });

  setInterval(() => {
    const conectado = !!socket && socket.readyState === 1;
    publicar('diagnostico', { ...stats, conectado });
    publicar('conexao', { aberta: conectado });
  }, 30000);

  Object.defineProperty(window, '__deckPainel', {
    value: Object.freeze({ versao: 1, estatisticas: () => ({ ...stats }) }),
    configurable: false,
    enumerable: false,
    writable: false,
  });
})();

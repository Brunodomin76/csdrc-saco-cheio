// Carrinho da tela de venda. As contas daqui só mostram o que vai acontecer: o servidor refaz todas.
// Dinheiro em centavos e peso em gramas, sempre inteiros, para arredondar igual ao servidor.
(() => {
    const $ = id => document.getElementById(id);
    const guarda = 'venda-' + $('venda').dataset.pessoa;
    const produtos = new Map([...document.querySelectorAll('[data-produto]')].map(b => [Number(b.dataset.produto), {
        id: Number(b.dataset.produto), nome: b.dataset.nome, quilo: b.dataset.unidade === 'kg',
        centavos: Number(b.dataset.centavos), saldo: Number(b.dataset.saldo),
    }]));

    const formato = /^(\d+|\d{1,3}(\.\d{3})+)(,\d+)?$/;
    /** Lê "1.234,5" como inteiro na casa pedida: 2 para centavos, 3 para gramas. Nulo quando não é um número assim. */
    const ler = (texto, casas) => {
        texto = texto.trim();
        if (!formato.test(texto)) return null;
        const [inteiro, decimal = ''] = texto.replaceAll('.', '').split(',');
        if (decimal.length > casas && /[1-9]/.test(decimal.slice(casas))) return null;
        return Number(inteiro) * 10 ** casas + Number(decimal.slice(0, casas).padEnd(casas, '0'));
    };
    const reais = centavos => (centavos / 100).toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
    const quilos = gramas => (gramas / 1000).toLocaleString('pt-BR', { maximumFractionDigits: 3 });
    const medida = (p, q) => p.quilo ? quilos(q) + ' kg' : q + ' un.';
    const metadeParaCima = (a, b) => Math.floor((2 * a + b) / (2 * b));
    const gramasPorValor = (valor, p) => metadeParaCima(valor * 1000, p.centavos);
    const totalDe = item => {
        const p = produtos.get(item.produtoId);
        return p.quilo ? metadeParaCima(item.quantidade * p.centavos, 1000) : item.quantidade * p.centavos;
    };

    // A chave acompanha o carrinho até a venda dar certo. Se a rede cair no meio, enviar de novo não vende duas vezes.
    const novo = () => ({ chave: crypto.randomUUID(), itens: [], desconto: '', pagamento: '', clienteId: null, entregar: false });
    let carrinho = novo();
    const opcaoDoCliente = () => carrinho.clienteId && [...$('cliente').options].find(o => Number(o.value) === carrinho.clienteId);
    try {
        const salvo = JSON.parse(sessionStorage.getItem(guarda));
        if (salvo?.chave) carrinho = { ...novo(), ...salvo, itens: salvo.itens.filter(i => produtos.has(i.produtoId)) };
        if (!opcaoDoCliente()) carrinho.clienteId = null;
    } catch { /* guardado ilegível: começa vazio */ }

    const noCarrinho = id => carrinho.itens.filter(i => i.produtoId === id).reduce((soma, i) => soma + i.quantidade, 0);
    const errar = texto => { $('erro').textContent = texto; $('erro').hidden = !texto; };
    let enviando = false, carrinhoAVista = false;

    const elemento = (tag, texto, extra = {}) => Object.assign(document.createElement(tag), { textContent: texto, ...extra });

    function desenhar() {
        sessionStorage.setItem(guarda, JSON.stringify(carrinho));
        $('itens').replaceChildren(...carrinho.itens.map((item, n) => {
            const p = produtos.get(item.produtoId);
            const linha = document.createElement('li');
            const texto = elemento('div', p.nome);
            texto.append(elemento('p', (p.quilo ? quilos(item.quantidade) + ' kg, ' : '') + reais(totalDe(item)), { className: 'sm mut' }));
            linha.append(texto);
            if (!p.quilo) {
                const campo = elemento('input', '', { type: 'text', inputMode: 'numeric', autocomplete: 'off', value: item.quantidade });
                campo.setAttribute('aria-label', 'Quantidade de ' + p.nome);
                campo.addEventListener('change', () => {
                    const q = /^\d+$/.test(campo.value.trim()) ? Number(campo.value) : 0;
                    if (q < 1) errar('Este produto é vendido por unidade inteira.');
                    else if (q > p.saldo) errar(`Só há ${medida(p, p.saldo)} de ${p.nome}.`);
                    else { errar(''); item.quantidade = q; }
                    desenhar();
                });
                linha.append(campo);
            }
            const tirar = elemento('button', 'Tirar', { type: 'button', className: 'l' });
            tirar.setAttribute('aria-label', 'Tirar ' + p.nome);
            tirar.addEventListener('click', () => { carrinho.itens.splice(n, 1); errar(''); desenhar(); });
            linha.append(tirar);
            return linha;
        }));
        const vazio = carrinho.itens.length === 0;
        $('itens').hidden = vazio;
        $('carrinho-vazio').hidden = !vazio;
        const cliente = opcaoDoCliente();
        $('cliente').value = carrinho.clienteId ?? '';
        $('cliente-fiado').hidden = !cliente;
        $('cliente-endereco').hidden = !(cliente && carrinho.entregar);
        if (cliente) {
            const { deve, limite, endereco } = cliente.dataset;
            $('cliente-fiado').textContent = Number(limite) || Number(deve) ? `Fiado: deve ${reais(deve)} de um limite de ${reais(limite)}.` : 'Sem limite de fiado.';
            $('cliente-endereco').textContent = endereco || 'Este cliente está sem endereço no cadastro.';
        }
        $('entregar').checked = carrinho.entregar;
        if (!carrinho.entregar && carrinho.pagamento === 'entrega') carrinho.pagamento = '';
        for (const b of document.querySelectorAll('[data-pagamento]')) {
            b.setAttribute('aria-pressed', b.dataset.pagamento === carrinho.pagamento);
            if (b.dataset.pagamento === 'entrega') b.hidden = !carrinho.entregar;
        }
        $('total').textContent = reais(total());
        $('ir-ao-carrinho').textContent = `Ver carrinho: ${carrinho.itens.length} ${carrinho.itens.length === 1 ? 'item' : 'itens'}, ${reais(total())}`;
        $('ir-ao-carrinho').hidden = vazio || carrinhoAVista;
        $('concluir').disabled = vazio || enviando;
        $('concluir').textContent = enviando ? 'Registrando…' : 'Concluir venda';
    }

    const total = () => Math.max(0, carrinho.itens.reduce((soma, i) => soma + totalDe(i), 0) - (ler(carrinho.desconto, 2) ?? 0));

    /** Soma à linha do produto ou, a granel, cria outra: cada saco pesado é uma linha. */
    function adicionar(p, quantidade, valor) {
        const livre = p.saldo - noCarrinho(p.id);
        if (quantidade > livre) return `Só há ${medida(p, p.saldo)} de ${p.nome}${livre < p.saldo ? ', contando o que já está no carrinho' : ''}.`;
        const igual = !p.quilo && carrinho.itens.find(i => i.produtoId === p.id);
        if (igual) igual.quantidade += quantidade;
        else carrinho.itens.push({ produtoId: p.id, quantidade, valor });
        desenhar();
        return '';
    }

    // Granel: peso ou valor, um calcula o outro.
    let granel = null, porValor = false;
    const pesagem = () => {
        const valor = ler($('granel-valor').value, 2);
        const gramas = porValor ? (valor === null ? null : gramasPorValor(valor, granel)) : ler($('granel-kg').value, 3);
        return gramas > 0 ? { gramas, valor: porValor ? $('granel-valor').value.trim() : null } : null;
    };
    function calcular() {
        const peso = pesagem();
        const custa = peso && totalDe({ produtoId: granel.id, quantidade: peso.gramas });
        const outro = porValor ? $('granel-kg') : $('granel-valor');
        outro.value = peso ? (porValor ? quilos(peso.gramas) : (custa / 100).toLocaleString('pt-BR', { minimumFractionDigits: 2 })) : '';
        $('granel-conta').textContent = peso ? `Pese ${quilos(peso.gramas)} kg. Fica ${reais(custa)}.` : '';
        $('granel-erro').hidden = true;
    }
    function abrirGranel(p) {
        granel = p;
        porValor = false;
        $('granel-nome').textContent = p.nome;
        $('granel-preco').textContent = `${reais(p.centavos)} por kg. Preencha o peso ou o valor.`;
        $('granel-kg').value = $('granel-valor').value = '';
        calcular();
        $('granel').showModal();
        $('granel-kg').focus();
    }
    $('granel-kg').addEventListener('input', () => { porValor = false; calcular(); });
    $('granel-valor').addEventListener('input', () => { porValor = true; calcular(); });
    for (const b of document.querySelectorAll('[data-peso]'))
        b.addEventListener('click', () => { $('granel-kg').value = b.dataset.peso; porValor = false; calcular(); });
    $('granel-cancelar').addEventListener('click', () => $('granel').close());
    $('granel').querySelector('form').addEventListener('submit', e => {
        e.preventDefault();
        const peso = pesagem();
        const erro = peso ? adicionar(granel, peso.gramas, peso.valor) : 'Informe o peso ou o valor, com vírgula antes das casas decimais.';
        $('granel-erro').textContent = erro;
        $('granel-erro').hidden = !erro;
        if (!erro) { errar(''); $('granel').close(); }
    });

    for (const b of document.querySelectorAll('[data-produto]'))
        b.addEventListener('click', () => {
            const p = produtos.get(Number(b.dataset.produto));
            if (p.quilo) abrirGranel(p);
            else errar(adicionar(p, 1, null));
        });

    let categoria = '';
    const simples = texto => texto.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim();
    function filtrar() {
        const texto = simples($('busca-venda').value);
        let achou = false;
        for (const b of document.querySelectorAll('[data-produto]')) {
            b.hidden = (categoria && b.dataset.categoria !== categoria) || !simples(b.dataset.nome + ' ' + b.dataset.categoria).includes(texto);
            achou ||= !b.hidden;
        }
        $('busca-vazia').hidden = achou;
    }
    $('busca-venda').addEventListener('input', filtrar);
    $('categorias').addEventListener('click', e => {
        const b = e.target.closest('[data-categoria]');
        if (!b) return;
        categoria = b.dataset.categoria;
        for (const outro of $('categorias').children) outro.setAttribute('aria-pressed', outro === b);
        filtrar();
    });

    for (const b of document.querySelectorAll('[data-pagamento]'))
        b.addEventListener('click', () => { carrinho.pagamento = b.dataset.pagamento; errar(''); desenhar(); });
    $('cliente').addEventListener('change', () => { carrinho.clienteId = Number($('cliente').value) || null; errar(''); desenhar(); });
    $('entregar').addEventListener('change', () => { carrinho.entregar = $('entregar').checked; errar(''); desenhar(); });
    $('desconto').value = carrinho.desconto;
    $('desconto').addEventListener('input', () => { carrinho.desconto = $('desconto').value; desenhar(); });

    $('carrinho').addEventListener('submit', async e => {
        e.preventDefault();
        if (enviando || carrinho.itens.length === 0) return;
        if (carrinho.entregar && !carrinho.clienteId) return errar('Escolha o cliente para fazer a entrega.');
        if (!carrinho.pagamento) return errar('Escolha a forma de pagamento.');
        if (carrinho.pagamento === 'fiado' && !carrinho.clienteId) return errar('Escolha o cliente para vender fiado.');
        errar('');
        enviando = true;
        desenhar();
        const mostrado = total();
        let destino = null;
        try {
            const r = await fetch('/vender', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    RequestVerificationToken: $('carrinho').querySelector('[name=__RequestVerificationToken]').value,
                },
                body: JSON.stringify({
                    ...carrinho,
                    itens: carrinho.itens.map(i => ({ produtoId: i.produtoId, quantidade: i.valor ? null : i.quantidade, valor: i.valor })),
                }),
            });
            if (r.headers.get('Content-Type')?.includes('json')) {
                const resposta = await r.json();
                if (r.ok) {
                    const aviso = resposta.repetida ? '?aviso=repetida' : Math.round(resposta.total * 100) !== mostrado ? '?aviso=total' : '';
                    destino = `/vendas/${resposta.id}${aviso}`;
                } else errar(resposta.erro);
            } else if (r.redirected || r.status === 400) errar('Sua sessão terminou. Atualize a página e entre de novo: o carrinho fica guardado.');
            else errar('O sistema não conseguiu registrar. Tente de novo: a venda não vai sair repetida.');
        } catch {
            errar('Sem resposta do sistema. Confira a internet e toque em Concluir de novo: a venda não vai sair repetida.');
        }
        if (destino) {
            sessionStorage.removeItem(guarda);
            location.assign(destino);
            return;
        }
        enviando = false;
        desenhar();
    });

    // No celular o carrinho fica depois dos produtos. O atalho some quando ele aparece.
    new IntersectionObserver(([alvo]) => { carrinhoAVista = alvo.isIntersecting; desenhar(); }).observe($('concluir'));

    // Ao voltar pelo navegador depois de uma venda, a página guardada em memória ainda mostraria o carrinho antigo.
    addEventListener('pageshow', e => { if (e.persisted) location.reload(); });

    // Quem vem de Clientes já chega com o cliente e, se pediu, com a última compra dele no carrinho.
    const { cliente: clientePedido, repetir } = $('venda').dataset;
    if (clientePedido) {
        // Sem isto, atualizar a página encheria o carrinho de novo.
        history.replaceState(null, '', '/vender');
        if (carrinho.itens.length > 0) errar('Já havia uma venda começada. Conclua ou tire os itens dela antes de atender outro cliente.');
        else {
            carrinho = { ...novo(), clienteId: Number(clientePedido) };
            $('desconto').value = '';
            const faltou = [];
            for (const { produtoId, quantidade } of JSON.parse(repetir || '[]')) {
                const p = produtos.get(produtoId);
                const da = p ? Math.min(quantidade, p.saldo - noCarrinho(produtoId)) : 0;
                if (da > 0) adicionar(p, da, null);
                if (da < quantidade) faltou.push(p ? `${p.nome} (há ${medida(p, p.saldo)})` : 'um produto que saiu de venda');
            }
            if (faltou.length > 0) errar(`Não deu para repetir tudo: ${faltou.join('; ')}.`);
        }
    }
    desenhar();
})();

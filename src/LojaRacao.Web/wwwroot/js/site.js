// No celular o menu rola para o lado: deixa o item da tela atual à vista.
document.querySelector('nav a[aria-current]')?.scrollIntoView({ block: 'nearest', inline: 'center' });

// Busca na lista da própria página, sem acento e sem diferença de maiúscula.
const simples = texto => texto.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim();
const busca = document.querySelector('[data-busca]');
busca?.addEventListener('input', () => {
    const itens = [...document.querySelectorAll('[data-q]')];
    for (const item of itens) item.hidden = !simples(item.dataset.q).includes(simples(busca.value));
    document.querySelector('[data-busca-vazia]').hidden = itens.some(item => !item.hidden);
});

// O que não dá para desfazer pede confirmação.
document.addEventListener('submit', e => {
    const pergunta = e.submitter?.dataset.confirma;
    if (pergunta && !confirm(pergunta)) e.preventDefault();
});

// Um toque duplo não registra duas vezes. Ao voltar pelo navegador, os botões funcionam de novo.
const travar = sim => document.querySelectorAll('form button').forEach(b => { b.disabled = sim; });
document.addEventListener('submit', e => setTimeout(() => { if (!e.defaultPrevented) travar(true); }));
addEventListener('pageshow', () => travar(false));

document.querySelector('[data-imprimir]')?.addEventListener('click', () => print());

document.querySelector('[data-copiar]')?.addEventListener('click', async e => {
    const campo = document.getElementById(e.target.dataset.copiar);
    const situacao = document.getElementById(campo.id + '-copiada');
    try {
        await navigator.clipboard.writeText(campo.value);
        situacao.textContent = 'Mensagem copiada.';
    } catch {
        campo.select();
        situacao.textContent = 'Não deu para copiar sozinho. O texto está selecionado: copie por ele.';
    }
});

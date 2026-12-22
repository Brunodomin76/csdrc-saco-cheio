// No celular o menu rola para o lado: deixa o item da tela atual à vista.
document.querySelector('nav a[aria-current]')?.scrollIntoView({ block: 'nearest', inline: 'center' });

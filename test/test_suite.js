// =====================================================================
// Suíte de Testes Automatizados - Projeção ICM HTML5
// Executável tanto localmente quanto no GitHub Actions (CI/CD)
// =====================================================================
const fs = require('fs');
const path = require('path');
const assert = require('assert');
const { execFileSync } = require('child_process');

const root = path.resolve(__dirname, '..');
let failures = 0;

function runTest(name, fn) {
  try {
    process.stdout.write(`  • ${name}... `);
    fn();
    console.log('\x1b[32mOK\x1b[0m');
  } catch (err) {
    failures++;
    console.log('\x1b[31mFALHA\x1b[0m');
    console.error(`    Erro: ${err.message}`);
  }
}

console.log('\n==================================================');
console.log('🧪 Iniciando Verificação de Integridade - Projeção ICM');
console.log('==================================================\n');

// 1. Verificação de Sintaxe JavaScript
console.log('1) Verificação de Sintaxe JavaScript (node -c):');
const jsFiles = [
  'server.js',
  'desktop/Compilar_Exe.js',
  'js/core.js',
  'js/bible.js',
  'js/modules/storage.js',
  'js/modules/media.js',
  'js/modules/projection.js',
  'js/modules/tree.js',
  'js/modules/remote.js'
];

jsFiles.forEach(file => {
  const fullPath = path.join(root, file);
  runTest(`Sintaxe ${file}`, () => {
    assert(fs.existsSync(fullPath), `Arquivo ${file} não encontrado`);
    execFileSync(process.execPath, ['-c', fullPath], { stdio: 'pipe' });
  });
});

// 2. Integridade dos Arquivos HTML Principais
console.log('\n2) Integridade dos Arquivos HTML e Interface:');
const htmlFiles = ['index.html', 'view.html', 'obs.html', 'controle.html'];

htmlFiles.forEach(file => {
  const fullPath = path.join(root, file);
  runTest(`Arquivo ${file}`, () => {
    assert(fs.existsSync(fullPath), `Arquivo ${file} não existe`);
    const content = fs.readFileSync(fullPath, 'utf8');
    assert(content.includes('<!DOCTYPE html>') || content.includes('<!doctype html>'), 'DOCTYPE ausente');
  });
});

runTest('Controles de Blackout e Freeze sem atalhos visuais', () => {
  const indexHtml = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  assert(indexHtml.includes('id="btnBlackout"'), 'Elemento #btnBlackout ausente');
  assert(indexHtml.includes('id="btnFreeze"'), 'Elemento #btnFreeze ausente');
  assert(!indexHtml.includes('>B</kbd>'), 'Botão não deve exibir tecla B');
  assert(!indexHtml.includes('>F</kbd>'), 'Botão não deve exibir tecla F');
  assert(!indexHtml.includes('Atalho: Tecla B'), 'Tooltip não deve mencionar Atalho: Tecla B');
  assert(!indexHtml.includes('Atalho: Tecla F'), 'Tooltip não deve mencionar Atalho: Tecla F');
});

runTest('Elementos de Busca Bíblica em index.html', () => {
  const indexHtml = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  assert(indexHtml.includes('id="inputBibleSearch"'), 'Elemento #inputBibleSearch ausente');
  assert(indexHtml.includes('id="btnClearBibleSearch"'), 'Elemento #btnClearBibleSearch ausente');
  assert(indexHtml.includes('id="bibleSearchResults"'), 'Elemento #bibleSearchResults ausente');
  assert(indexHtml.includes('placeholder="Pesquisar por título do louvor ou mídia..."'), 'Placeholder de busca de louvores incorreto');
});

// 3. Validação do Mecanismo de Busca Bíblica
console.log('\n3) Validação do Mecanismo Bíblico (js/bible.js):');
runTest('Parser de referências e busca textual', () => {
  const bibleAcfPath = path.join(root, 'bible', 'acf.js');
  assert(fs.existsSync(bibleAcfPath), 'bible/acf.js ausente');
  eval(fs.readFileSync(bibleAcfPath, 'utf8'));

  global.bibleacf = bibleacf;
  global.bibleversion = 'acf';
  global.$ = function() {
    return {
      ready: function(cb) { if (cb) cb(); return this; },
      val: function() { return ''; },
      text: function() { return this; },
      modal: function() { return this; },
      hide: function() { return this; },
      show: function() { return this; },
      html: function() { return this; },
      append: function() { return this; },
      find: function() { return this; },
      addClass: function() { return this; },
      removeClass: function() { return this; },
      scrollTop: function() { return 0; },
      offset: function() { return { top: 0 }; },
      focus: function() { return this; },
      off: function() { return this; },
      on: function() { return this; },
      click: function() { return this; },
      change: function() { return this; },
      fadeIn: function() { return this; }
    };
  };
  global.$.each = function(arr, fn) {
    if (Array.isArray(arr)) arr.forEach((v, i) => fn(i, v));
  };
  global.document = { ready: function() {} };
  global.window = {};

  eval(fs.readFileSync(path.join(root, 'js', 'bible.js'), 'utf8'));

  assert(typeof parsearReferenciaBiblica === 'function', 'parsearReferenciaBiblica não é função');
  assert(typeof obterIndiceBuscaBiblia === 'function', 'obterIndiceBuscaBiblia não é função');
  assert(typeof destacarTermosBuscaBiblia === 'function', 'destacarTermosBuscaBiblia não é função');

  // Testes de parser
  const rSl = parsearReferenciaBiblica('Sl 23', bibleacf);
  assert.strictEqual(rSl.b, 18, 'Salmos index 18');
  assert.strictEqual(rSl.c, 22, 'Capítulo 23 index 22');

  const rJn = parsearReferenciaBiblica('João 3:16', bibleacf);
  assert.strictEqual(rJn.b, 42, 'João index 42');
  assert.strictEqual(rJn.c, 2, 'Capítulo 3 index 2');
  assert.strictEqual(rJn.from, 15, 'Versículo 16 index 15');

  const r1Co = parsearReferenciaBiblica('1co 13:4-7', bibleacf);
  assert.strictEqual(r1Co.b, 45, '1 Coríntios index 45');
  assert.strictEqual(r1Co.c, 12, 'Capítulo 13 index 12');
  assert.strictEqual(r1Co.from, 3, 'Versículo 4 index 3');
  assert.strictEqual(r1Co.to, 6, 'Versículo 7 index 6');

  // Teste de índice
  const idx = obterIndiceBuscaBiblia('acf');
  assert(idx.length > 31000, 'ACF deve conter mais de 31.000 versículos');

  const match = idx.filter(i => i.normText.includes('pastor') && i.normText.includes('faltara'));
  assert(match.length >= 1, 'Deve encontrar Sl 23:1');
  assert.strictEqual(match[0].bookName, 'Salmos');
  assert.strictEqual(match[0].chapterNum, 23);
  assert.strictEqual(match[0].verseNum, 1);
});

// 4. Validação da Busca de Louvores (js/modules/tree.js)
console.log('\n4) Validação da Busca de Louvores (js/modules/tree.js):');
runTest('Busca estritamente por título (sem busca interna na letra)', () => {
  const treeCode = fs.readFileSync(path.join(root, 'js', 'modules', 'tree.js'), 'utf8');
  assert(!treeCode.includes('normContent'), 'normContent ainda presente em tree.js');
  assert(treeCode.includes('var normTitle = normalizarTextoBusca(song.title);'), 'normTitle ausente');
  assert(treeCode.includes('isMatch = terms.every(function(t) { return normTitle.includes(t); });'), 'Filtro deve checar apenas normTitle');
});

// 5. Validação dos Atalhos no Teclado (js/core.js)
console.log('\n5) Validação dos Atalhos no Teclado (js/core.js):');
runTest('Remoção de B e F do keydown com preservação de setas', () => {
  const coreCode = fs.readFileSync(path.join(root, 'js', 'core.js'), 'utf8');
  assert(!coreCode.includes('e.which == 70'), 'Atalho F ainda presente');
  assert(!coreCode.includes('e.which == 66'), 'Atalho B ainda presente');
  assert(!coreCode.includes('toggleFreeze()'), 'toggleFreeze() ainda chamado no keydown');
  assert(coreCode.includes('e.which == 38 || e.which == 37'), 'Seta para cima/esquerda ausente');
  assert(coreCode.includes('e.which == 40 || e.which == 39'), 'Seta para baixo/direita ausente');
});

// 6. Validação do Banco de Dados Litúrgico
console.log('\n6) Validação do Banco de Dados Litúrgico (data/data.json):');
runTest('Estrutura de dados válida e não corrompida', () => {
  const dataPath = path.join(root, 'data', 'data.json');
  assert(fs.existsSync(dataPath), 'data/data.json ausente');
  const jsonContent = fs.readFileSync(dataPath, 'utf8');
  const parsed = JSON.parse(jsonContent);
  assert(Array.isArray(parsed), 'data.json deve ser um array de categorias');
  assert(parsed.length > 0, 'data.json não deve estar vazio');
  const totalLouvores = parsed.reduce((acc, cat) => acc + (cat.songs ? cat.songs.length : 0), 0);
  assert(totalLouvores > 500, `Esperado acervo com mais de 500 louvores (encontrados: ${totalLouvores})`);
});

// 7. Validação do Módulo de Avisos e Quebras de Linha (Issue #1)
console.log('\n7) Validação do Módulo de Avisos (Issue #1 - Preservação de ENTER e Linhas Vazias):');

// Simulação de ambiente mínimo para carregar projection.js no Node
global.window = global.window || {};
global.window.addEventListener = global.window.addEventListener || (() => {});
global.window.removeEventListener = global.window.removeEventListener || (() => {});
global.document = global.document || {};
global.document.querySelectorAll = global.document.querySelectorAll || (() => []);
global.document.getElementById = global.document.getElementById || (() => null);
global.document.addEventListener = global.document.addEventListener || (() => {});

const projectionModule = require(path.join(root, 'js', 'modules', 'projection.js'));
const normFn = projectionModule.normalizarTextoAviso;
const convFn = projectionModule.converterTextoParaHtmlAviso;

runTest('Normalização de HTML contenteditable para texto limpo (ENTER simples e salto de linhas)', () => {
  assert(typeof normFn === 'function', 'normalizarTextoAviso deve ser uma função');
  assert(typeof convFn === 'function', 'converterTextoParaHtmlAviso deve ser uma função');

  // Caso 1: Quebra simples de linha gerada por ENTER
  const t1 = normFn('Linha 1<div>Linha 2</div>');
  assert.strictEqual(t1, 'Linha 1\nLinha 2', 'ENTER simples deve gerar exatamente 1 quebra de linha');

  // Caso 2: Pressionar ENTER para saltar uma linha dando espaço entre linhas (<div><br></div>)
  const t2 = normFn('Linha 1<div>Linha 2</div><div><br></div><div>Linha 3</div>');
  assert.strictEqual(t2, 'Linha 1\nLinha 2\n\nLinha 3', 'Salto de linha com ENTER deve produzir 2 quebras seguidas');

  // Caso 3: Múltiplos saltos de linha consecutivos (2 linhas vazias)
  const t3 = normFn('Linha 1<div><br></div><div><br></div><div>Linha 2</div>');
  assert.strictEqual(t3, 'Linha 1\n\n\nLinha 2', 'Múltiplos saltos de linha devem preservar todas as linhas vazias');

  // Caso 4: Estrutura baseada em parágrafos (<p>...</p>)
  const t4 = normFn('<p>Culto Especial</p><p><br></p><p>Quinta-feira às 19:30</p>');
  assert.strictEqual(t4, 'Culto Especial\n\nQuinta-feira às 19:30', 'Formato com tag p deve preservar espaçamento');

  // Caso 5: Quebras tradicionais <br>
  const t5 = normFn('Linha 1<br>Linha 2<br><br>Linha 3');
  assert.strictEqual(t5, 'Linha 1\nLinha 2\n\nLinha 3', 'Tags <br> e <br><br> devem ser convertidas corretamente');
});

runTest('Conversão de texto para HTML de projeção (viewSlides e livesongs)', () => {
  // Teste de conversão para projeção: newlines devem virar tags <br> reais
  const htmlResult = convFn('Aviso Importante\n\nReunião de Jovens\nSábado às 16:00');
  assert.strictEqual(
    htmlResult,
    'Aviso Importante<br><br>Reunião de Jovens<br>Sábado às 16:00',
    'HTML de projeção deve conter <br><br> para o espaço vertical de linha vazia'
  );

  // Sanitização de tags perigosas e escape de entidades
  const safeHtml = convFn('Aviso com <script>alert(1)</script> & "aspas"');
  assert(!safeHtml.includes('<script>'), 'Tags de script não devem ser injetadas');
  assert(safeHtml.includes('&amp;'), 'Caractere & deve ser escapado para &amp;');
  assert(safeHtml.includes('&quot;'), 'Aspas devem ser escapadas para &quot;');
});

runTest('Resiliência de CSS (white-space: pre-wrap) em view.css, style.css e obs.html', () => {
  const viewCss = fs.readFileSync(path.join(root, 'css', 'view.css'), 'utf8');
  const styleCss = fs.readFileSync(path.join(root, 'css', 'style.css'), 'utf8');
  const obsHtml = fs.readFileSync(path.join(root, 'obs.html'), 'utf8');

  assert(viewCss.includes('white-space: pre-wrap;'), 'css/view.css deve conter white-space: pre-wrap para .warning-body');
  assert(styleCss.includes('white-space: pre-wrap;'), 'css/style.css deve conter white-space: pre-wrap para .warning-body');
  assert(obsHtml.includes('white-space: pre-wrap;'), 'obs.html deve conter white-space: pre-wrap para .lower-third-text');
});

runTest('Proteção de digitação em contenteditable no keydown de js/core.js', () => {
  const coreCode = fs.readFileSync(path.join(root, 'js', 'core.js'), 'utf8');
  assert(
    coreCode.includes('[contenteditable="true"]:focus'),
    'keydown deve ignorar atalhos quando elemento contenteditable estiver focado'
  );
  assert(
    coreCode.includes('convAvisoHtmlFn'),
    'js/core.js deve carregar avisos no modal usando conversor de HTML com <br>'
  );
  assert(
    coreCode.includes('normAvisoFn'),
    'js/core.js deve normalizar conteúdo do aviso ao salvar'
  );
});

// 8. Validação da Importação e Persistência do Acervo de Louvores
console.log('\n8) Validação da Importação e Persistência do Acervo de Louvores:');
const storageModule = require(path.join(root, 'js', 'modules', 'storage.js'));
const normalizarFn = storageModule.normalizarEstruturaLouvores;

runTest('Normalização de acervo nativo [ { name, songs } ]', () => {
  const input = [
    { name: 'Pasta A', songs: [{ title: 'Hino 1', content: 'Letra 1' }] },
    { name: 'Pasta B', songs: [{ title: 'Hino 2', content: 'Letra 2' }] }
  ];
  const res = normalizarFn(input);
  assert(Array.isArray(res) && res.length === 2, 'Deve manter as duas pastas');
  assert.strictEqual(res[0].name, 'Pasta A');
  assert.strictEqual(res[0].songs[0].title, 'Hino 1');
  assert.strictEqual(res[1].songs[0].title, 'Hino 2');
});

runTest('Normalização de objeto envelopado { data: [...] } ou { dados: [...] }', () => {
  const inputData = {
    data: [
      { name: 'Coletânea Jovem', songs: [{ title: 'Louvor 10', content: 'Texto 10' }] }
    ]
  };
  const res1 = normalizarFn(inputData);
  assert(Array.isArray(res1) && res1.length === 1, 'Deve extrair array de .data');
  assert.strictEqual(res1[0].name, 'Coletânea Jovem');

  const inputDados = {
    dados: [
      { name: 'Coletânea Crianças', songs: [{ title: 'Louvor C', content: 'Texto C' }] }
    ]
  };
  const res2 = normalizarFn(inputDados);
  assert(Array.isArray(res2) && res2.length === 1, 'Deve extrair array de .dados');
  assert.strictEqual(res2[0].name, 'Coletânea Crianças');
});

runTest('Normalização de objeto com categorias { categories: [...] }', () => {
  const input = {
    categories: [
      { title: 'Culto Especial', louvores: [{ nome: 'Hino da Vitória', letra: 'Glória a Deus' }] }
    ]
  };
  const res = normalizarFn(input);
  assert(Array.isArray(res) && res.length === 1, 'Deve converter categories para pastas');
  assert.strictEqual(res[0].name, 'Culto Especial');
  assert.strictEqual(res[0].songs[0].title, 'Hino da Vitória');
  assert.strictEqual(res[0].songs[0].content, 'Glória a Deus');
});

runTest('Normalização de lista plana de canções { songs: [...] } ou array [ { title, content } ]', () => {
  const inputSongs = {
    songs: [
      { title: 'Cantai ao Senhor', content: 'Um cântico novo' },
      { title: 'Grande é o Senhor', content: 'Digno de louvor' }
    ]
  };
  const res1 = normalizarFn(inputSongs);
  assert(Array.isArray(res1) && res1.length === 1, 'Deve encapsular songs soltos em uma pasta padrão');
  assert.strictEqual(res1[0].songs.length, 2);
  assert.strictEqual(res1[0].songs[0].title, 'Cantai ao Senhor');

  const inputArray = [
    { title: 'Cântico 1', content: 'Verso 1' },
    { title: 'Cântico 2', content: 'Verso 2' }
  ];
  const res2 = normalizarFn(inputArray);
  assert(Array.isArray(res2) && res2.length === 1, 'Deve encapsular array de canções em uma pasta padrão');
  assert.strictEqual(res2[0].songs.length, 2);
  assert.strictEqual(res2[0].songs[1].title, 'Cântico 2');
});

runTest('Tratamento resiliente de entradas nulas, inválidas ou vazias', () => {
  assert.strictEqual(normalizarFn(null), null, 'null deve retornar null');
  assert.strictEqual(normalizarFn(undefined), null, 'undefined deve retornar null');
  assert.strictEqual(normalizarFn(''), null, 'string vazia deve retornar null');
  assert.strictEqual(normalizarFn(12345), null, 'número deve retornar null');
  assert.strictEqual(normalizarFn({}), null, 'objeto sem chaves válidas deve retornar null');
});

runTest('Prioridade do IndexedDB (app_custom_data_json) no carregamento de js/core.js', () => {
  const coreCode = fs.readFileSync(path.join(root, 'js', 'core.js'), 'utf8');
  assert(
    coreCode.includes('app_custom_data_json'),
    'carregaLouvores deve consultar "app_custom_data_json" no MediaDB'
  );
  assert(
    coreCode.includes('processarImportacaoLouvores'),
    'js/core.js deve exportar a função global processarImportacaoLouvores'
  );
  assert(
    coreCode.includes('restaurarColetaneaPadrao'),
    'js/core.js deve exportar a função global restaurarColetaneaPadrao'
  );
  assert(
    coreCode.includes('salvarAcervoCompleto'),
    'salvamento do editor e importação devem usar salvarAcervoCompleto'
  );
});

runTest('Endpoint HTTP POST /api/data em server.js e ProjecaoICM.cs', () => {
  const serverCode = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
  const csCode = fs.readFileSync(path.join(root, 'desktop', 'ProjecaoICM.cs'), 'utf8');
  assert(
    serverCode.includes("pathname === '/api/data' && req.method === 'POST'"),
    'server.js deve implementar POST /api/data para persistir data/data.json'
  );
  assert(
    csCode.includes('pathName == "/api/data" && req.Method == "POST"'),
    'ProjecaoICM.cs deve implementar POST /api/data para persistir data/data.json'
  );
});

runTest('Interface do usuário (index.html) possui opções de Importar e Restaurar Padrão', () => {
  const indexHtml = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  assert(
    indexHtml.includes('id="btnRestaurarPadrao"'),
    'index.html deve conter botão #btnRestaurarPadrao'
  );
  assert(
    indexHtml.includes('id="import"'),
    'index.html deve conter botão #import para abrir modal de importação'
  );
  assert(
    indexHtml.includes('id="fileImport"'),
    'index.html deve conter input #fileImport'
  );
});

// ----------------------------------------------------
// 9. Preservação do Slide Ativo na Adição e Remoção da Fila de Projeção
// ----------------------------------------------------
console.log('\n9) Validação da Preservação do Slide Ativo na Fila de Projeção (Sem Reset Indevido):');

runTest('Funções globais de rastreamento semântico em js/modules/projection.js', () => {
  const projCode = fs.readFileSync(path.join(root, 'js', 'modules', 'projection.js'), 'utf8');
  assert(
    projCode.includes('function obterInfoSlideAtivo('),
    'projection.js deve definir obterInfoSlideAtivo'
  );
  assert(
    projCode.includes('function resolverNovoSlideAtivo('),
    'projection.js deve definir resolverNovoSlideAtivo'
  );
  assert(
    projCode.includes('function removerItemDaProjecao('),
    'projection.js deve definir removerItemDaProjecao'
  );
  assert(
    projCode.includes('window.obterInfoSlideAtivo = obterInfoSlideAtivo'),
    'projection.js deve exportar obterInfoSlideAtivo no window'
  );
  assert(
    projCode.includes('window.resolverNovoSlideAtivo = resolverNovoSlideAtivo'),
    'projection.js deve exportar resolverNovoSlideAtivo no window'
  );
  assert(
    projCode.includes('window.removerItemDaProjecao = removerItemDaProjecao'),
    'projection.js deve exportar removerItemDaProjecao no window'
  );
});

runTest('Sincronização e classes no DOM do Reveal em view.html', () => {
  const viewHtml = fs.readFileSync(path.join(root, 'view.html'), 'utf8');
  assert(
    viewHtml.includes('Reveal.slide(slideNum, 0, 0);'),
    'view.html deve navegar com Reveal.slide(slideNum, 0, 0)'
  );
  assert(
    viewHtml.includes("sec.classList.add('present');"),
    'reloadReveal em view.html deve aplicar classe .present ao slide ativo'
  );
  assert(
    viewHtml.includes("sec.removeAttribute('hidden');"),
    'reloadReveal em view.html deve remover atributo hidden do slide ativo'
  );
});

runTest('Rastreamento de slide na adição e exclusão em fila simulada', () => {
  const vm = require('vm');
  const projCode = fs.readFileSync(path.join(root, 'js', 'modules', 'projection.js'), 'utf8');

  const noop = () => {};
  const mockJQueryObj = {
    on: () => mockJQueryObj,
    off: () => mockJQueryObj,
    append: () => mockJQueryObj,
    html: () => mockJQueryObj,
    click: () => mockJQueryObj,
    each: () => mockJQueryObj,
    addClass: () => mockJQueryObj,
    removeClass: () => mockJQueryObj,
    attr: () => '',
    show: () => mockJQueryObj,
    hide: () => mockJQueryObj,
    ready: (fn) => { if (typeof fn === 'function') fn(); return mockJQueryObj; }
  };
  const mockJQuery = function() { return mockJQueryObj; };
  mockJQuery.each = function(arr, fn) { if (Array.isArray(arr)) arr.forEach((item, idx) => fn(idx, item)); };

  const mockWindow = {
    addEventListener: noop,
    removeEventListener: noop,
    location: { protocol: 'http:' }
  };

  const sandbox = {
    dados: [
      {
        name: "Coletânea",
        songs: [
          { title: "01 - Hino 1", content: "Estrofe 1\n\nEstrofe 2\n\nEstrofe 3" },
          { title: "02 - Hino 2", content: "Estrofe 1\n\nEstrofe 2" },
          { title: "03 - Hino 3", content: "Estrofe 1\n\nEstrofe 2\n\nEstrofe 3\n\nEstrofe 4" }
        ]
      }
    ],
    projecao: [],
    projecaoAtiva: 0,
    window: mockWindow,
    document: {
      querySelectorAll: () => [],
      getElementById: () => null
    },
    $: mockJQuery,
    jQuery: mockJQuery,
    console: console,
    setTimeout: noop,
    clearTimeout: noop,
    setInterval: noop,
    clearInterval: noop,
    BroadcastChannel: function() { return { postMessage: noop, close: noop }; },
    localStorage: { setItem: noop, getItem: () => null }
  };
  vm.createContext(sandbox);

  // Executa o trecho relevante de projection.js no sandbox
  vm.runInContext(projCode, sandbox);

  const { obterInfoSlideAtivo, resolverNovoSlideAtivo, removerItemDaProjecao } = sandbox;

  // 1. Fila vazia inicia em 0
  assert.strictEqual(sandbox.projecaoAtiva, 0);

  // 2. Adiciona Hino 0 (3 estrofes: slides 1, 2, 3; slide 4 é tela padrão intermediária)
  sandbox.projecao.push({ id: 0, folderId: 0, type: "s" });
  // Projeta Estrofe 2 (slide 2)
  sandbox.projecaoAtiva = 2;
  let info = obterInfoSlideAtivo(sandbox.projecaoAtiva);
  assert.strictEqual(info.subOffset, 1, 'Slide 2 corresponde à 2ª estrofe (subOffset 1)');

  // 3. Adiciona Hino 1 (2 estrofes) ao fim da fila
  sandbox.projecao.push({ id: 1, folderId: 0, type: "s" });
  let novoSlide = resolverNovoSlideAtivo(info);
  assert.strictEqual(novoSlide, 2, 'Adicionar hino não deve alterar índice do slide ativo anterior');

  // 4. Adiciona passagem Bíblica (3 versículos) ao fim da fila
  sandbox.projecao.push({ b: 0, c: 0, from: 0, to: 2, type: "b" });
  novoSlide = resolverNovoSlideAtivo(info);
  assert.strictEqual(novoSlide, 2, 'Adicionar bíblia não deve alterar índice do slide ativo');

  // 5. Agora o operador projeta o Hino 1, Estrofe 1 (que está no slide 6: hino 0 ocupa 1,2,3,4; hino 1 começa no 5, estrofe 1 é 6)
  sandbox.projecaoAtiva = 6;
  info = obterInfoSlideAtivo(sandbox.projecaoAtiva);
  assert.strictEqual(info.itemRef.id, 1, 'Deve identificar que o slide 6 pertence ao Hino 1');

  // 6. Exclui o item anterior (Hino 0, index 0 na fila)
  sandbox.projecao.splice(0, 1);
  novoSlide = resolverNovoSlideAtivo(info);
  // Agora Hino 1 é o primeiro da fila (slides 1, 2, 3). Estrofe 1 deve ser o slide 2!
  assert.strictEqual(novoSlide, 2, 'Excluir item anterior deve remapear slide ativo para a mesma estrofe sem resetar para tela padrão');

  // 7. Agora exclui o item que está ativo no momento (Hino 1)
  info = obterInfoSlideAtivo(novoSlide);
  sandbox.projecao.splice(0, 1); // remove Hino 1
  novoSlide = resolverNovoSlideAtivo(info);
  assert.strictEqual(novoSlide, 0, 'Excluir o próprio item sendo projetado deve resetar limpa e corretamente para a Tela Padrão (0)');
});

// ----------------------------------------------------
// 10. Validação da Otimização de Memória e Processador (Evicção de Blobs, Revogação de URLs, Desacoplamento de Sync Ocioso e Reconciliação Diferencial)
// ----------------------------------------------------
console.log('\n10) Validação da Otimização de Memória e Processador:');

runTest('Gerenciamento de Ciclo de Vida de Blobs e ObjectURLs em js/modules/media.js', () => {
  const mediaCode = fs.readFileSync(path.join(root, 'js', 'modules', 'media.js'), 'utf8');
  assert(
    mediaCode.includes('var MAX_ACTIVE_BLOBS =') && mediaCode.includes('var blobAccessOrder ='),
    'media.js deve definir MAX_ACTIVE_BLOBS e blobAccessOrder para política LRU de evicção'
  );
  assert(
    mediaCode.includes('function revogarBlobMidia(') && mediaCode.includes('URL.revokeObjectURL('),
    'media.js deve implementar revogarBlobMidia com chamada explícita a URL.revokeObjectURL'
  );
  assert(
    mediaCode.includes('function obterIdsMidiasEmUso(') && mediaCode.includes('function limparCacheMidiasInativas('),
    'media.js deve implementar obterIdsMidiasEmUso e limparCacheMidiasInativas'
  );
  assert(
    mediaCode.includes('function purgarCacheExcedenteSeNecessario('),
    'media.js deve implementar purgarCacheExcedenteSeNecessario antes de alocar novos ObjectURLs'
  );
  assert(
    !mediaCode.includes('MediaDB.save(idVid, typedBlob)'),
    'escanearPastasAutomaticas não deve salvar blobs pesados de vídeo no IndexedDB a cada ciclo de varredura'
  );
});

runTest('Desacoplamento e Liberação de Hardware / VRAM em view.html', () => {
  const viewHtml = fs.readFileSync(path.join(root, 'view.html'), 'utf8');
  assert(
    viewHtml.includes('canvas.width = 0;') && viewHtml.includes('canvas.height = 0;'),
    'ocultarCanvasCongelado deve zerar dimensões do canvas para desalocar o buffer de 1080p da GPU/RAM'
  );
  assert(
    viewHtml.includes('function armazenarTelaoBlobUrl(') && viewHtml.includes('URL.revokeObjectURL(antiga)'),
    'view.html deve implementar armazenarTelaoBlobUrl com revogação explícita da URL anterior'
  );
  assert(
    viewHtml.includes('mEl.pause();') && viewHtml.includes('mEl.removeAttribute(\'src\');') && viewHtml.includes('mEl.load();'),
    'reloadReveal deve pausar, desvincular src e chamar load() nos elementos de vídeo/áudio antigos antes de recriar o DOM'
  );
  assert(
    viewHtml.includes('function obterVideoAtivoParaSync(somenteSeTocando)') &&
    viewHtml.includes('if (somenteSeTocando && (sVid.paused || sVid.ended || sVid.readyState < 2)) return null;'),
    'obterVideoAtivoParaSync deve suportar somenteSeTocando para anular ticks periódicos em vídeos pausados ou estáticos'
  );
});

runTest('Throttling e Caching Diferencial em js/modules/remote.js', () => {
  const remoteCode = fs.readFileSync(path.join(root, 'js', 'modules', 'remote.js'), 'utf8');
  assert(
    remoteCode.includes('if (!activeRow) return;'),
    'notificarEstadoRemoto com isVideoTickOnly deve abortar imediatamente se não houver linha de vídeo ativa'
  );
  assert(
    remoteCode.includes('var minThrottle = isVideoTickOnly ? 1000 : 350;'),
    'enviarEstadoRemoto deve limitar a telemetria periódica de vídeo a no mínimo 1000ms'
  );
  assert(
    remoteCode.includes('cachedLiveSlides !== null && cachedLiveQueue !== null && lastCachedSlidesVersion === curVer'),
    'construirSnapshotRemoto deve reutilizar slides e fila cacheados sem reconsultar o DOM quando a versão da lista for idêntica'
  );
});

runTest('Reconciliação DOM sem Recriação Desnecessária em controle.html', () => {
  const controleHtml = fs.readFileSync(path.join(root, 'controle.html'), 'utf8');
  assert(
    controleHtml.includes('lastRenderedSlidesSig') && controleHtml.includes('lastRenderedQueueSig'),
    'controle.html deve manter assinaturas das listas para evitar destruição e recriação do DOM a cada tick'
  );
  assert(
    controleHtml.includes('listEl.querySelectorAll(\'.slide-list-item\').forEach('),
    'controle.html deve atualizar apenas a classe active quando a estrutura dos slides for idêntica'
  );
});

runTest('Gerenciamento de Streams e Concorrência em desktop/ProjecaoICM.cs', () => {
  const csCode = fs.readFileSync(path.join(root, 'desktop', 'ProjecaoICM.cs'), 'utf8');
  assert(
    csCode.includes('using (MemoryStream headerBuf = new MemoryStream())'),
    'ReadHttpRequest deve envolver headerBuf em bloco using para descarte imediato da memória'
  );
  assert(
    csCode.includes('lock (s)') && csCode.includes('lock (stream)'),
    'ProjecaoICM.cs deve sincronizar escritas SSE simultâneas com lock para prevenir corrupção de sockets'
  );
  assert(
    csCode.includes('// Conexão encerrada pelo cliente prematuramente'),
    'CopyFileSlice deve tratar desconexões prematuras do cliente durante streaming sem vazar threads'
  );
});

// 11. Validação do Aspect Ratio e Redimensionamento da Pré-visualização
console.log('11) Validação do Aspect Ratio e Redimensionamento da Pré-visualização:');

runTest('Estrutura HTML e classes de proporção em index.html e css/style.css', () => {
  const indexHtml = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  const styleCss = fs.readFileSync(path.join(root, 'css', 'style.css'), 'utf8');

  assert(indexHtml.includes('id="previewContainer"'), 'index.html deve conter #previewContainer');
  assert(indexHtml.includes('id="previewRatioWrapper"'), 'index.html deve conter #previewRatioWrapper');
  assert(indexHtml.includes('id="previewAspectRatioBadge"'), 'index.html deve conter #previewAspectRatioBadge');
  assert(styleCss.includes('.preview-card-body'), 'style.css deve definir .preview-card-body');
  assert(styleCss.includes('.preview-ratio-wrapper'), 'style.css deve definir .preview-ratio-wrapper');
  assert(styleCss.includes('aspect-ratio: 16 / 9;'), 'style.css deve definir aspect-ratio padrão 16 / 9');
  assert(styleCss.includes('max-height: 38vh;'), 'style.css deve restringir altura máxima a 38vh para harmonizar com a lista');
});

runTest('Desbloqueio de Escala e Telemetria de Dimensões em view.html', () => {
  const viewHtml = fs.readFileSync(path.join(root, 'view.html'), 'utf8');

  assert(
    viewHtml.includes('minScale: 0.01'),
    'Reveal.initialize em view.html deve configurar minScale: 0.01 para permitir que a miniatura escale sem corte'
  );
  assert(
    viewHtml.includes('function getTelaoDimensions()'),
    'view.html deve implementar getTelaoDimensions() para calcular largura, altura e aspect ratio'
  );
  assert(
    viewHtml.includes('action: \'TELAO_DIMENSIONS\''),
    'view.html deve emitir TELAO_DIMENSIONS no evento resize quando janela for o telão externo'
  );
  assert(
    viewHtml.includes('aspectRatio: dims.aspectRatio'),
    'view.html deve enviar aspectRatio nas mensagens TELAO_READY e TELAO_DIMENSIONS'
  );
});

runTest('Lógica de Cálculo e Sincronização de Aspect Ratio em js/modules/projection.js', () => {
  const vm = require('vm');
  const projCode = fs.readFileSync(path.join(root, 'js', 'modules', 'projection.js'), 'utf8');

  const noop = () => {};
  const mockJQueryObj = {
    on: () => mockJQueryObj,
    off: () => mockJQueryObj,
    append: () => mockJQueryObj,
    html: () => mockJQueryObj,
    click: () => mockJQueryObj,
    each: () => mockJQueryObj,
    addClass: () => mockJQueryObj,
    removeClass: () => mockJQueryObj,
    attr: () => '',
    show: () => mockJQueryObj,
    hide: () => mockJQueryObj,
    ready: (fn) => { if (typeof fn === 'function') fn(); return mockJQueryObj; }
  };
  const mockJQuery = function() { return mockJQueryObj; };
  mockJQuery.each = function(arr, fn) { if (Array.isArray(arr)) arr.forEach((item, idx) => fn(idx, item)); };

  const storageMap = {};
  const mockLocalStorage = {
    getItem: (k) => storageMap[k] || null,
    setItem: (k, v) => { storageMap[k] = String(v); },
    removeItem: (k) => { delete storageMap[k]; }
  };

  const badgeEl = { textContent: '', className: '', title: '', addEventListener: noop };
  const wrapperEl = { style: {} };
  const containerEl = { clientWidth: 320 };

  const mockWindow = {
    addEventListener: noop,
    removeEventListener: noop,
    location: { protocol: 'http:' },
    innerHeight: 900,
    innerWidth: 1600
  };

  const mockDoc = {
    querySelectorAll: () => [],
    getElementById: (id) => {
      if (id === 'previewAspectRatioBadge') return badgeEl;
      if (id === 'previewRatioWrapper') return wrapperEl;
      if (id === 'previewContainer') return containerEl;
      return null;
    },
    addEventListener: noop,
    readyState: 'complete'
  };

  const sandbox = {
    dados: [],
    projecao: [],
    projecaoAtiva: 0,
    window: mockWindow,
    document: mockDoc,
    localStorage: mockLocalStorage,
    $: mockJQuery,
    jQuery: mockJQuery,
    console: console,
    Date: Date,
    Math: Math,
    parseFloat: parseFloat,
    parseInt: parseInt,
    isNaN: isNaN,
    setTimeout: noop,
    clearTimeout: noop,
    setInterval: noop,
    clearInterval: noop
  };

  vm.createContext(sandbox);
  vm.runInContext(projCode, sandbox);

  assert(typeof sandbox.ajustarAspectPreview === 'function', 'ajustarAspectPreview deve ser exportada');
  assert(typeof sandbox.alternarProximaProporcaoPreview === 'function', 'alternarProximaProporcaoPreview deve ser exportada');

  // Teste 1: Configuração para 16:9 padrão
  let r1 = sandbox.ajustarAspectPreview(16 / 9, false);
  assert.strictEqual(r1.text, '16:9');
  assert.strictEqual(r1.cssRatio, '16 / 9');
  assert.strictEqual(badgeEl.textContent, '16:9');
  assert.strictEqual(wrapperEl.style.aspectRatio, '16 / 9');

  // Teste 2: Configuração para 4:3 vinda do Telão externo
  let r2 = sandbox.ajustarAspectPreview(4 / 3, true);
  assert.strictEqual(r2.text, '4:3');
  assert.strictEqual(r2.cssRatio, '4 / 3');
  assert.strictEqual(r2.isFromTelao, true);
  assert.strictEqual(badgeEl.textContent, '4:3');
  assert(badgeEl.className.includes('badge-success'), 'Badge deve ter classe de sucesso quando sincronizado com Telão');

  // Teste 3: Alternância manual de proporções (4:3 -> 16:10 -> 16:9)
  let r3 = sandbox.alternarProximaProporcaoPreview();
  assert.strictEqual(r3.text, '16:10');
  assert.strictEqual(r3.isFromTelao, false);
  assert(badgeEl.className.includes('badge-secondary'));

  let r4 = sandbox.alternarProximaProporcaoPreview();
  assert.strictEqual(r4.text, '16:9');

  // Teste 4: Mensagem TELAO_DIMENSIONS recebida do telão
  sandbox.processarMensagemJanela({
    action: 'TELAO_DIMENSIONS',
    aspectRatio: 1.333333
  });
  assert.strictEqual(badgeEl.textContent, '4:3');
  assert(badgeEl.className.includes('badge-success'));

  // Teste 5: Telão fechado restaura aspecto
  sandbox.processarMensagemJanela({
    action: 'TELAO_CLOSED'
  });
  // Após fechamento, não deve mais estar marcado como isFromTelao
  assert.strictEqual(badgeEl.className.includes('badge-secondary'), true);
});

// 12. Validação da Quebra de Linha Automática de Versículos na Fila de Projeção
console.log('12) Validação da Quebra de Linha Automática de Versículos na Fila de Projeção:');

runTest('Regras CSS de quebra automática em css/style.css e controle.html', () => {
  const styleCss = fs.readFileSync(path.join(root, 'css', 'style.css'), 'utf8');
  const controleHtml = fs.readFileSync(path.join(root, 'controle.html'), 'utf8');

  assert(
    styleCss.includes('#livesongs td') && styleCss.includes('white-space: normal !important;'),
    '#livesongs td deve definir white-space: normal !important para permitir quebra de linha'
  );
  assert(
    styleCss.includes('.scripture-text') && styleCss.includes('word-wrap: break-word !important;'),
    '.scripture-text deve definir word-wrap: break-word !important'
  );
  assert(
    styleCss.includes('#projections td') && styleCss.includes('white-space: normal !important;'),
    '#projections td deve permitir quebra de linha para títulos e referências longas'
  );
  assert(
    controleHtml.includes('.slide-list-item .s-body') && controleHtml.includes('white-space: normal;'),
    'controle.html deve permitir quebra de linha em .slide-list-item .s-body'
  );
});

runTest('Estrutura de classes semânticas de versículos em js/modules/projection.js', () => {
  const projCode = fs.readFileSync(path.join(root, 'js', 'modules', 'projection.js'), 'utf8');

  assert(
    projCode.includes('class="row-scripture"'),
    'Linhas de versículos bíblicos em #livesongs devem conter a classe row-scripture'
  );
  assert(
    projCode.includes('class="scripture-label"') && projCode.includes('class="scripture-text"'),
    'Células de versículos devem conter classes scripture-label e scripture-text'
  );
});

// 13. Validação da Versão 2.3 do Sistema em Todos os Componentes
console.log('\n13) Validação da Versão 2.3 em Todos os Componentes:');

runTest('Versão 2.3 em index.html, js/core.js, server.js e C#', () => {
  const indexHtml = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  assert(indexHtml.includes('v2.3'), 'index.html deve conter versão v2.3');
  assert(!indexHtml.includes('v2.2.2'), 'index.html não deve conter versão v2.2.2 residual');

  const coreJs = fs.readFileSync(path.join(root, 'js', 'core.js'), 'utf8');
  assert(coreJs.includes('v2.3'), 'js/core.js deve conter v2.3');
  assert(!coreJs.includes('v2.2.2'), 'js/core.js não deve conter v2.2.2 residual');

  const serverJs = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
  assert(serverJs.includes("SYSTEM_VERSION = '2.3'"), "server.js SYSTEM_VERSION deve ser '2.3'");
  assert(!serverJs.includes('v2.2.2'), 'server.js não deve conter v2.2.2 residual');

  const csCode = fs.readFileSync(path.join(root, 'desktop', 'ProjecaoICM.cs'), 'utf8');
  assert(csCode.includes('[assembly: AssemblyVersion("2.3.0.0")]'), 'ProjecaoICM.cs AssemblyVersion deve ser 2.3.0.0');
  assert(csCode.includes('[assembly: AssemblyFileVersion("2.3.0.0")]'), 'ProjecaoICM.cs AssemblyFileVersion deve ser 2.3.0.0');
  assert(csCode.includes('BundleVersion = "2.3"'), 'ProjecaoICM.cs BundleVersion deve ser 2.3');
  assert(!csCode.includes('2.2.2'), 'ProjecaoICM.cs não deve conter 2.2.2');

  const previewCsPath = path.join(root, 'desktop', 'Gerar_Social_Preview.cs');
  if (fs.existsSync(previewCsPath)) {
    const previewCs = fs.readFileSync(previewCsPath, 'utf8');
    assert(previewCs.includes('2.3'), 'Gerar_Social_Preview.cs deve conter 2.3');
    assert(!previewCs.includes('2.2.2'), 'Gerar_Social_Preview.cs não deve conter 2.2.2');
  }

  const workflowYml = fs.readFileSync(path.join(root, '.github', 'workflows', 'build-and-release.yml'), 'utf8');
  assert(workflowYml.includes("'2.3'"), 'build-and-release.yml deve ter fallback 2.3');
  assert(!workflowYml.includes("'2.2.2'"), 'build-and-release.yml não deve ter fallback 2.2.2');
});

// 14. Validação da Remoção de Dependências Não Usadas e Otimização de Memória
console.log('\n14) Validação da Remoção de Dependências Não Usadas e Otimizações de Memória:');

runTest('Remoção de dependências não usadas (scss, grid e reboot duplicados)', () => {
  assert(!fs.existsSync(path.join(root, 'css', 'bootstrap-grid.min.css')), 'bootstrap-grid.min.css deve ter sido removido');
  assert(!fs.existsSync(path.join(root, 'css', 'bootstrap-reboot.min.css')), 'bootstrap-reboot.min.css deve ter sido removido');
  assert(!fs.existsSync(path.join(root, 'css', 'theme', 'source')), 'css/theme/source não deve existir');
  assert(!fs.existsSync(path.join(root, 'css', 'theme', 'template')), 'css/theme/template não deve existir');

  const indexHtml = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  assert(!indexHtml.includes('bootstrap-grid.min.css'), 'index.html não deve importar bootstrap-grid.min.css');
  assert(!indexHtml.includes('bootstrap-reboot.min.css'), 'index.html não deve importar bootstrap-reboot.min.css');
});

runTest('Otimizações anti-vazamento de memória em JavaScript e C#', () => {
  const mediaJs = fs.readFileSync(path.join(root, 'js', 'modules', 'media.js'), 'utf8');
  assert(mediaJs.includes('while (blobAccessOrder.length >= MAX_ACTIVE_BLOBS)'), 'purgarCacheExcedenteSeNecessario deve usar loop while completo');
  assert(!mediaJs.includes('file: file,'), 'processarArquivo e adicionarMidiaAvulsa não devem reter objetos File em memória RAM');

  const storageJs = fs.readFileSync(path.join(root, 'js', 'modules', 'storage.js'), 'utf8');
  assert(storageJs.includes('delete mediaClean.file;'), 'sanitizarDadosParaJson deve limpar propriedades de File');
  assert(storageJs.includes('delete mediaClean.fileHandle;'), 'sanitizarDadosParaJson deve limpar propriedades de FileHandle');

  const viewHtml = fs.readFileSync(path.join(root, 'view.html'), 'utf8');
  assert(viewHtml.includes('viewIndexedDbInstance'), 'view.html deve reutilizar instância de conexão do IndexedDB');

  const csCode = fs.readFileSync(path.join(root, 'desktop', 'ProjecaoICM.cs'), 'utf8').replace(/\r\n/g, '\n');
  assert(csCode.includes('finally\n                    {\n                        lock (_sync) { _hostClients.Remove(stream); }'), 'ProjecaoICM.cs deve ter finally guard para hostClients');
  assert(csCode.includes('finally\n                {\n                    lock (_sync) { _remoteClients.Remove(stream); }'), 'ProjecaoICM.cs deve ter finally guard para remoteClients');
  assert(csCode.includes('_picLogo.Image.Dispose()'), 'ProjecaoICM.cs deve descartar explicitamente imagem do logo em FormClosing');
});

// 15. Validação da Contagem Regressiva Pré-Culto (Pre-Service Countdown Timer)
console.log('\n15) Validação da Contagem Regressiva Pré-Culto (Timer Pre-Service):');

runTest('Estrutura de Controles e Modal em index.html', () => {
  const indexHtml = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  assert(indexHtml.includes('id="btnCountdown"'), 'index.html deve conter botão #btnCountdown na barra de navegação');
  assert(indexHtml.includes('id="countdownNavBadge"'), 'index.html deve conter badge de tempo #countdownNavBadge');
  assert(indexHtml.includes('id="alertCountdownActive"'), 'index.html deve conter alerta pulsante #alertCountdownActive');
  assert(indexHtml.includes('id="alertCountdownTimer"'), 'index.html deve conter span #alertCountdownTimer');
  assert(indexHtml.includes('id="modalCountdown"'), 'index.html deve conter modal #modalCountdown');
  assert(indexHtml.includes('id="modalCountdownDigits"'), 'index.html deve conter visor de dígitos #modalCountdownDigits');
  assert(indexHtml.includes('id="modalCountdownStatusBadge"'), 'index.html deve conter badge de status no modal');
  assert(indexHtml.includes('btn-cd-preset'), 'index.html deve conter botões de preset .btn-cd-preset');
  assert(indexHtml.includes('id="cdInputMinutos"'), 'index.html deve conter campo de minutos #cdInputMinutos');
  assert(indexHtml.includes('id="cdInputSegundos"'), 'index.html deve conter campo de segundos #cdInputSegundos');
  assert(indexHtml.includes('id="cdInputTitulo"'), 'index.html deve conter campo de título #cdInputTitulo');
  assert(indexHtml.includes('id="cdInputSubtitulo"'), 'index.html deve conter campo de subtítulo #cdInputSubtitulo');
  assert(indexHtml.includes('id="cdInputFinalMsg"'), 'index.html deve conter campo de mensagem final #cdInputFinalMsg');
  assert(indexHtml.includes('id="cdSelectTheme"'), 'index.html deve conter seletor de tema #cdSelectTheme');
  assert(indexHtml.includes('id="cdAutoDismissSec"'), 'index.html deve conter seletor de auto fechar #cdAutoDismissSec');
  assert(indexHtml.includes('id="cdBtnStart"'), 'index.html deve conter botão #cdBtnStart');
  assert(indexHtml.includes('id="cdBtnPause"'), 'index.html deve conter botão #cdBtnPause');
  assert(indexHtml.includes('id="cdBtnStop"'), 'index.html deve conter botão #cdBtnStop');
  assert(indexHtml.includes('id="cdBtnAdd1Min"'), 'index.html deve conter botão #cdBtnAdd1Min');
  assert(indexHtml.includes('id="cdBtnSub1Min"'), 'index.html deve conter botão #cdBtnSub1Min');
});

runTest('Camada de Overlay e Renderização no Telão (view.html e view.css)', () => {
  const viewHtml = fs.readFileSync(path.join(root, 'view.html'), 'utf8');
  assert(viewHtml.includes('id="countdownOverlay"'), 'view.html deve conter camada #countdownOverlay');
  assert(viewHtml.includes('id="countdownTitle"'), 'view.html deve conter elemento de título #countdownTitle');
  assert(viewHtml.includes('id="countdownSubtitle"'), 'view.html deve conter elemento de subtítulo #countdownSubtitle');
  assert(viewHtml.includes('id="countdownClockBox"'), 'view.html deve conter container do relógio #countdownClockBox');
  assert(viewHtml.includes('id="countdownMin"'), 'view.html deve conter dígitos de minutos #countdownMin');
  assert(viewHtml.includes('id="countdownColon"'), 'view.html deve conter dois-pontos piscante #countdownColon');
  assert(viewHtml.includes('id="countdownSec"'), 'view.html deve conter dígitos de segundos #countdownSec');
  assert(viewHtml.includes('id="countdownProgressBar"'), 'view.html deve conter barra de progresso #countdownProgressBar');
  assert(viewHtml.includes('id="countdownFinalBox"'), 'view.html deve conter caixa de mensagem final #countdownFinalBox');
  assert(viewHtml.includes('id="countdownFinalText"'), 'view.html deve conter texto de mensagem final #countdownFinalText');
  assert(viewHtml.includes('atualizarCountdownOverlay'), 'view.html deve implementar atualizarCountdownOverlay()');
  assert(viewHtml.includes('renderizarQuadroCountdown'), 'view.html deve implementar renderizarQuadroCountdown()');
  assert(viewHtml.includes("funcName === 'COUNTDOWN'") || viewHtml.includes("funcName === 'COUNTDOWN_STATE'"), 'view.html deve escutar comandos COUNTDOWN / COUNTDOWN_STATE');

  const viewCss = fs.readFileSync(path.join(root, 'css', 'view.css'), 'utf8');
  assert(viewCss.includes('.countdown-overlay'), 'view.css deve definir classe .countdown-overlay');
  assert(viewCss.includes('.countdown-overlay.theme-icm'), 'view.css deve definir tema ICM clássico');
  assert(viewCss.includes('.countdown-overlay.theme-dark'), 'view.css deve definir tema escuro cinema');
  assert(viewCss.includes('.countdown-overlay.theme-transparent'), 'view.css deve definir tema transparente');
  assert(viewCss.includes('.countdown-digits'), 'view.css deve definir classe .countdown-digits');
  assert(viewCss.includes('.countdown-colon'), 'view.css deve definir classe .countdown-colon');
  assert(viewCss.includes('.countdown-progress-bar'), 'view.css deve definir classe .countdown-progress-bar');
  assert(viewCss.includes('.countdown-final-box'), 'view.css deve definir classe .countdown-final-box');
});

runTest('Integração com Transmissão OBS Studio / vMix (obs.html)', () => {
  const obsHtml = fs.readFileSync(path.join(root, 'obs.html'), 'utf8');
  assert(obsHtml.includes('id="obsCountdownWrapper"'), 'obs.html deve conter container #obsCountdownWrapper');
  assert(obsHtml.includes('id="obsCountdownDigits"'), 'obs.html deve conter visor digital #obsCountdownDigits');
  assert(obsHtml.includes('id="obsCountdownTitle"'), 'obs.html deve conter título #obsCountdownTitle');
  assert(obsHtml.includes('id="obsCountdownSubtitle"'), 'obs.html deve conter subtítulo #obsCountdownSubtitle');
  assert(obsHtml.includes('id="obsCountdownFinalText"'), 'obs.html deve conter texto final #obsCountdownFinalText');
  assert(obsHtml.includes('atualizarObsCountdown'), 'obs.html deve implementar atualizarObsCountdown()');
  assert(obsHtml.includes('renderizarObsCountdown'), 'obs.html deve implementar renderizarObsCountdown()');
  assert(obsHtml.includes("action === 'COUNTDOWN'") || obsHtml.includes("action === 'COUNTDOWN_STATE'"), 'obs.html deve processar COUNTDOWN / COUNTDOWN_STATE');
});

runTest('Controle Remoto Celular via Wi-Fi (controle.html e js/modules/remote.js)', () => {
  const controleHtml = fs.readFileSync(path.join(root, 'controle.html'), 'utf8');
  assert(controleHtml.includes('id="rmBtnCountdown"'), 'controle.html deve conter botão rápido #rmBtnCountdown');
  assert(controleHtml.includes('id="rmCountdownCard"'), 'controle.html deve conter card dedicado #rmCountdownCard');
  assert(controleHtml.includes('id="rmCountdownDigits"'), 'controle.html deve conter dígitos #rmCountdownDigits');
  assert(controleHtml.includes('id="rmBtnCountdownPause"'), 'controle.html deve conter botão pausar #rmBtnCountdownPause');
  assert(controleHtml.includes('id="rmBtnCountdownAdd1"'), 'controle.html deve conter botão +1m #rmBtnCountdownAdd1');
  assert(controleHtml.includes('id="rmBtnCountdownStop"'), 'controle.html deve conter botão parar #rmBtnCountdownStop');
  assert(controleHtml.includes('id="rmModalCountdown"'), 'controle.html deve conter modal #rmModalCountdown');
  assert(controleHtml.includes('btn-rm-preset'), 'controle.html deve conter presets de tempo .btn-rm-preset');

  const remoteJs = fs.readFileSync(path.join(root, 'js', 'modules', 'remote.js'), 'utf8');
  assert(remoteJs.includes('countdown:'), 'construirSnapshotRemoto deve incluir estado de countdown');
  assert(remoteJs.includes("case 'COUNTDOWN_START':"), 'executarComandoRemoto deve tratar COUNTDOWN_START');
  assert(remoteJs.includes("case 'COUNTDOWN_PAUSE':"), 'executarComandoRemoto deve tratar COUNTDOWN_PAUSE');
  assert(remoteJs.includes("case 'COUNTDOWN_ADJUST':"), 'executarComandoRemoto deve tratar COUNTDOWN_ADJUST');
  assert(remoteJs.includes("case 'COUNTDOWN_STOP':"), 'executarComandoRemoto deve tratar COUNTDOWN_STOP');
});

runTest('Ciclo de Vida e Sincronização em js/modules/projection.js', () => {
  const proj = require(path.join(root, 'js', 'modules', 'projection.js'));
  assert(typeof proj.iniciarCountdown === 'function', 'iniciarCountdown deve ser exportado');
  assert(typeof proj.pausarRetomarCountdown === 'function', 'pausarRetomarCountdown deve ser exportado');
  assert(typeof proj.ajustarTempoCountdown === 'function', 'ajustarTempoCountdown deve ser exportado');
  assert(typeof proj.pararCountdown === 'function', 'pararCountdown deve ser exportado');
  assert(typeof proj.obterEstadoCountdown === 'function', 'obterEstadoCountdown deve ser exportado');

  // Teste de início do timer
  proj.iniciarCountdown(300, { title: 'CULTO ESPECIAL', theme: 'dark', autoDismissSec: 10 });
  let st = proj.obterEstadoCountdown();
  assert(st.active === true, 'Timer deve estar ativo');
  assert(st.paused === false, 'Timer não deve estar pausado');
  assert(st.totalSec === 300, 'Total deve ser 300 segundos');
  assert(st.title === 'CULTO ESPECIAL', 'Título customizado deve ser aplicado');
  assert(st.theme === 'dark', 'Tema escuro deve ser aplicado');
  assert(st.targetEndTime > Date.now(), 'targetEndTime deve estar no futuro');

  // Teste de pausa
  proj.pausarRetomarCountdown();
  st = proj.obterEstadoCountdown();
  assert(st.paused === true, 'Timer deve estar pausado');
  assert(st.targetEndTime === 0, 'targetEndTime deve ser zerado enquanto pausado');

  // Teste de retomada
  proj.pausarRetomarCountdown();
  st = proj.obterEstadoCountdown();
  assert(st.paused === false, 'Timer deve estar despausado');
  assert(st.targetEndTime > Date.now(), 'targetEndTime deve ser recalculado após retomar');

  // Teste de ajuste de tempo (+60s)
  const prevTarget = st.targetEndTime;
  proj.ajustarTempoCountdown(60);
  st = proj.obterEstadoCountdown();
  assert(st.targetEndTime >= prevTarget + 59000, 'targetEndTime deve aumentar em ~60s');

  // Teste de parada
  proj.pararCountdown();
  st = proj.obterEstadoCountdown();
  assert(st.active === false, 'Timer deve estar inativo após parada');
});

// 16. Validação da Projeção de Texto Bíblico no Módulo Mobile
console.log('\n16) Validação da Projeção de Texto Bíblico no Módulo Mobile:');

runTest('Interface e comando ADD_BIBLE_PASSAGE no controle.html e remote.js', () => {
  const controleHtml = fs.readFileSync(path.join(root, 'controle.html'), 'utf8');
  assert(controleHtml.includes('id="rmTabBtnBible"'), 'controle.html deve ter aba Bíblia');
  assert(controleHtml.includes('id="rmTabBible"'), 'controle.html deve ter painel #rmTabBible');
  assert(controleHtml.includes('id="rmBibleVersion"'), 'controle.html deve ter seletor de versão ACF/NVI');
  assert(controleHtml.includes('ADD_BIBLE_PASSAGE'), 'controle.html deve enviar ADD_BIBLE_PASSAGE');

  const remoteJs = fs.readFileSync(path.join(root, 'js', 'modules', 'remote.js'), 'utf8');
  assert(remoteJs.includes("case 'ADD_BIBLE_PASSAGE':"), 'remote.js deve tratar ADD_BIBLE_PASSAGE');
  assert(remoteJs.includes('adicionarBibliaRemotaAFila'), 'remote.js deve implementar adicionarBibliaRemotaAFila');
});

// 17. Validação do Sistema de Log Unificado (projecao_icm_log.txt, reciclagem de 5 dias)
console.log('\n17) Validação do Sistema de Log Unificado (5 dias):');

runTest('Inclusão do AppLogger e rotas /api/log + reciclagem em server.js', () => {
  assert(fs.existsSync(path.join(root, 'js', 'modules', 'logger.js')), 'js/modules/logger.js deve existir');
  ['index.html', 'view.html', 'obs.html', 'controle.html'].forEach((f) => {
    const html = fs.readFileSync(path.join(root, f), 'utf8');
    assert(html.includes('js/modules/logger.js'), `${f} deve carregar js/modules/logger.js`);
  });

  const serverMod = require(path.join(root, 'server.js'));
  const crypto = require('crypto');
  const tmpLogDir = fs.mkdtempSync(path.join(os.tmpdir(), 'icm_log_test_'));
  try {
    const logger = serverMod.createSystemLogger(tmpLogDir);
    fs.writeFileSync(
      logger.LogPath || path.join(tmpLogDir, 'projecao_icm_log.txt'),
      '# ===== PROJECAO ICM v2.3 =====\n# LOG_CREATED_AT=' + new Date(Date.now() - (6 * 86400 * 1000)).toISOString() + '\n# RECYCLE_DAYS=5\nantigo\n',
      'utf8'
    );
    const recycled = logger.recycleIfExpired();
    assert(recycled === true, 'Logger de server.js deve reciclar arquivo com mais de 5 dias');
    const dec = serverMod.decryptEmbeddedToken();
    const hex = crypto.createHash('sha256').update(dec, 'utf8').digest('hex');
    assert(hex === 'aee7d9d1c996c96069e8f1920ee67fd462cc81e256779b0a840aaa591cc5d259', 'Token descriptografado deve corresponder ao SHA-256 esperado');
    assert(serverMod.isPreservedUpdatePath('data/data.json') === true, 'data/data.json deve ser preservado');
    assert(serverMod.isPreservedUpdatePath('server_settings.json') === true, 'server_settings.json deve ser preservado');
  } finally {
    try { fs.rmSync(tmpLogDir, { recursive: true, force: true }); } catch (e) {}
  }
});

// 18. Validação de Layout, Imagens da Contagem, Proporção do Preview, Updater e Persistência
console.log('\n18) Validação de Layout v2.3, Preview, Updater Seguro e Configurações Persistentes:');

runTest('Controles inferiores, imagens da contagem, proporção da prévia e correções de log', () => {
  const indexHtml = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  assert(indexHtml.includes('id="bottomLiveControlsBar"'), 'index.html deve ter barra inferior centralizada #bottomLiveControlsBar');
  assert(indexHtml.includes('id="cdBgImgInput"') && indexHtml.includes('id="cdLogoImgRemoveBtn"'), 'Modal de contagem deve permitir alterar/remover imagens');
  assert(!indexHtml.includes('<img id="mediaViewerImg" src=""'), '#mediaViewerImg não deve iniciar com src=""');
  assert(!indexHtml.includes('/api/update/apply'), 'Updater não deve ficar na página de transmissão (index.html)');

  const viewCss = fs.readFileSync(path.join(root, 'css', 'view.css'), 'utf8');
  assert(viewCss.includes('font-size: 76.8px'), 'view.css deve fixar escala base em px no stage 1920x1080');

  const viewHtml = fs.readFileSync(path.join(root, 'view.html'), 'utf8');
  assert(viewHtml.includes('size * 19.2'), 'changeFontSize em view.html deve converter para px baseado em 1920px');

  const mediaJs = fs.readFileSync(path.join(root, 'js', 'modules', 'media.js'), 'utf8');
  assert(mediaJs.includes('item.mediaItem && item.mediaItem.id'), 'obterIdsMidiasEmUso deve proteger mediaItem.id');
  assert(mediaJs.includes("removeAttr('src')"), 'media.js deve usar removeAttr(src) em vez de string vazia');

  const csCode = fs.readFileSync(path.join(root, 'desktop', 'ProjecaoICM.cs'), 'utf8');
  assert(!csCode.includes('github_' + 'pat_11'), 'Código-fonte não deve expor PAT em texto plano');
  assert(csCode.includes('ServerSettingsManager'), 'ProjecaoICM.cs deve persistir porta e estado do PIN');
  assert(csCode.includes('ApplyPortChange'), 'MainForm deve permitir alterar a porta do servidor');
  assert(csCode.includes('lblQrHint.Size = new Size(198, 56)'), 'Hint do QR Code deve ter altura 56px sem truncamento');
});

console.log('\n==================================================');
if (failures === 0) {
  console.log('✅ \x1b[32mTODOS OS TESTES PASSARAM COM SUCESSO!\x1b[0m');
  console.log('==================================================\n');
  process.exit(0);
} else {
  console.error(`❌ \x1b[31m${failures} TESTE(S) FALHARAM!\x1b[0m`);
  console.log('==================================================\n');
  process.exit(1);
}

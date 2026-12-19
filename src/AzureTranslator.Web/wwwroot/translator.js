const source = document.querySelector('#Text');
const length = document.querySelector('#length');
source?.addEventListener('input', () => { length.textContent = `${source.value.length} / ${source.maxLength}`; });
const copy = document.querySelector('#copy-output');
copy?.addEventListener('click', async () => {
    try {
        await navigator.clipboard.writeText(document.querySelector('#translation-output').textContent);
        copy.textContent = 'Скопійовано';
    } catch {
        copy.textContent = 'Не вдалося скопіювати';
    }
});

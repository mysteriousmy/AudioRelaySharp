try {
    const {createAwAuiRuntime} = await import('./_content/AwAUI.Browser/awaui-boot.js');
    // Release packages use HTTP Brotli negotiation and the original WASM.
    // Don't probe individual .gz URLs on a plain static server.
    const runtime = await createAwAuiRuntime({compressedWasmFallback: 'none'});
    await runtime.runMain(runtime.getConfig().mainAssemblyName, []);
    document.querySelector('#load').remove();
} catch (error) {
    console.error(error);
    document.querySelector('small').textContent = '播放器加载失败，请检查网络并刷新页面。';
}

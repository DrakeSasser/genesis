import './fonts'
import './app.css'
import { mount } from 'svelte'
import App from './App.svelte'
import { api } from './lib/api'
import { applyLayout, loadClosed } from './lib/layout.svelte'
import { applyText, loadText } from './lib/text'
import { apply, load } from './lib/theme'
import { setWorlds } from './lib/world.svelte'

// Before anything is drawn, so the page never flashes the standard look.
applyText(loadText())
apply(load())
applyLayout()

// Which world this is comes first: what the browser remembers depends on it.
try { setWorlds(await api.worlds()) } catch { /* the page says what's wrong */ }
loadClosed()

export default mount(App, { target: document.getElementById('app')! })

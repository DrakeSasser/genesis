import './fonts'
import './app.css'
import { mount } from 'svelte'
import App from './App.svelte'
import { applyLayout } from './lib/layout.svelte'
import { applyText, loadText } from './lib/text'
import { apply, load } from './lib/theme'

// Before anything is drawn, so the page never flashes the standard look.
applyText(loadText())
apply(load())
applyLayout()

export default mount(App, { target: document.getElementById('app')! })

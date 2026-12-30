import './fonts'
import './app.css'
import { mount } from 'svelte'
import Player from './Player.svelte'
import { applyLayout, loadClosed } from './lib/layout.svelte'
import { applyText, loadText } from './lib/text'
import { apply, load } from './lib/theme'

applyText(loadText())
apply(load())
applyLayout()
loadClosed()

export default mount(Player, { target: document.getElementById('app')! })

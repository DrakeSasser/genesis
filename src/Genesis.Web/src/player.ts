import './fonts'
import './app.css'
import { mount } from 'svelte'
import Player from './Player.svelte'
import { applyLayout } from './lib/layout.svelte'
import { applyText, loadText } from './lib/text'
import { apply, load } from './lib/theme'

applyText(loadText())
apply(load())
applyLayout()

export default mount(Player, { target: document.getElementById('app')! })

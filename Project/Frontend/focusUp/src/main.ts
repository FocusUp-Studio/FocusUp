import { createApp } from 'vue'
import { createPinia } from 'pinia'

import App from './App.vue'
import router from './router'

import '@fontsource-variable/figtree'
import '@fontsource-variable/figtree/wght-italic.css'
import '@fortawesome/fontawesome-free/css/all.min.css'

import './styles/base.css'
import './styles/variables.css'
import './styles/components.css'

const app = createApp(App)

app.use(createPinia())
app.use(router)

app.mount('#app')

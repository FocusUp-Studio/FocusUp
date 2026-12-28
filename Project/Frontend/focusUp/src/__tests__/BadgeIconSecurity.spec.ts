import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import SafeBadgeIcon from '@/components/ui/SafeBadgeIcon.vue'
import { parseBadgeIcon } from '@/utils/badgeIcon'
import { getBadgeImgByIdApi } from '@/api/badge.api'
import { mockHttp } from './testSupport'

const validIcon =
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path fill="currentColor" d="M0 0L1 1Z"/></svg>'

describe('Sichere Badge-Grafik', () => {
  it('stellt eine zugelassene Pfadgeometrie mit currentColor dar', () => {
    const wrapper = mount(SafeBadgeIcon, { props: { markup: validIcon } })
    expect(wrapper.get('svg').attributes('viewBox')).toBe('0 0 512 512')
    expect(wrapper.get('path').attributes('d')).toBe('M0 0L1 1Z')
    expect(wrapper.get('path').attributes('fill')).toBe('currentColor')
    wrapper.unmount()
  })

  it('übernimmt für Pfadgeometrie keine externen Füll-URLs', () => {
    const wrapper = mount(SafeBadgeIcon, {
      props: {
        markup:
          '<svg xmlns="http://www.w3.org/2000/svg"><path d="M0 0L1 1" fill="url(https://evil.invalid/x)"/></svg>',
      },
    })
    expect(wrapper.get('svg').attributes('onload')).toBeUndefined()
    expect(wrapper.get('path').attributes('onclick')).toBeUndefined()
    expect(wrapper.get('path').attributes('fill')).toBe('currentColor')
    wrapper.unmount()
  })

  it('lässt Badge-Dateien nicht ausserhalb des vorgesehenen Pfads abrufen', async () => {
    mockHttp()
    await expect(getBadgeImgByIdApi('../auth/me')).rejects.toThrow('Ungültiger Badge-Bezeichner')
  })

  it.each([
    '<svg xmlns="http://www.w3.org/2000/svg"><script>alert(1)</script></svg>',
    '<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"><path d="M0 0L1 1Z"/></svg>',
    '<svg xmlns="http://www.w3.org/2000/svg"><path d="M0 0L1 1Z" onclick="alert(1)"/></svg>',
    '<svg xmlns="http://www.w3.org/2000/svg"><image href="https://evil.invalid/x"/></svg>',
    '<svg xmlns="http://www.w3.org/2000/svg"><foreignObject><div xmlns="http://www.w3.org/1999/xhtml">test</div></foreignObject></svg>',
    '<svg xmlns="http://www.w3.org/2000/svg"><use href="https://evil.invalid/x"/></svg>',
    '<!DOCTYPE svg [<!ENTITY payload SYSTEM "file:///etc/passwd">]><svg xmlns="http://www.w3.org/2000/svg"/>',
    '<img src=x onerror=alert(1)>',
    '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 Infinity 0"/>',
  ])('lehnt aktive, fehlerhafte oder ressourcenintensive Inhalte ab: %s', (markup) => {
    expect(parseBadgeIcon(markup)).toBeNull()
    const wrapper = mount(SafeBadgeIcon, { props: { markup } })
    expect(wrapper.find('svg').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
    wrapper.unmount()
  })
})

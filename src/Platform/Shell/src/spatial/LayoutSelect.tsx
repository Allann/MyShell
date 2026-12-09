import type { LayoutSetting } from './screens.ts';

/** Layout: Auto | Classic | Spatial. */
export function LayoutSelect({ setting, onChange }: { setting: LayoutSetting; onChange: (setting: LayoutSetting) => void }) {
  return <label className="layout-setting">Layout
    <select aria-label="Layout" value={setting} onChange={event => onChange(event.target.value as LayoutSetting)}>
      <option value="auto">Auto</option>
      <option value="classic">Classic</option>
      <option value="spatial">Spatial</option>
    </select>
  </label>;
}

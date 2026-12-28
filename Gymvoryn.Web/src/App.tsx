import Portal from '@gymvoryn/portal'
import { authPath } from './api/identity'

export default function App() {
  return <Portal path={authPath} local={import.meta.env.VITE_GYM_MODE === 'local'} />
}

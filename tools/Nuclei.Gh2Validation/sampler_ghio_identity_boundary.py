"""Mark entry and return around the unchanged GH2 identity script."""
import os
root = os.environ['NUCLEI_SAMPLER_GHIO_ROOT']
with open(os.path.join(root, 'identity-entry.txt'), 'w') as marker:
    marker.write('entered identity wrapper')
identity = os.path.join(os.path.dirname(__file__), 'gh2_identity.py')
with open(identity, 'rb') as source:
    code = compile(source.read(), identity, 'exec')
exec(code, {'__file__': identity, '__name__': '__main__'})
with open(os.path.join(root, 'identity-returned.txt'), 'w') as marker:
    marker.write('identity script returned')

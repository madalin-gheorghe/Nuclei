"""Keep source payloads intact and compare saved native archives."""
import hashlib
import re
import System
import xml.etree.ElementTree as ET
from GH_IO.Serialization import GH_Archive
from System.IO.Compression import ZipFile, ZipArchiveMode
from GrasshopperIO import IO


def gh1_tree(path):
    a = GH_Archive()
    if not a.ReadFromFile(path): raise IOError(path)
    return ET.fromstring(a.Serialize_Xml().encode('utf-8'))


def group_nodes(root):
    return root.find(".//chunk[@name='DefinitionObjects']")


def container(blob):
    return blob.find("./chunks/chunk[@name='Container']")


def identity(blob):
    return container(blob).find("./items/item[@name='InstanceGuid']").text


def sync_fields(target, donor, names):
    for key in names:
        old = target.find("item[@name='%s']" % key)
        new = donor.find("item[@name='%s']" % key)
        if old is not None: target.remove(old)
        if new is not None: target.append(new)
    target.set('count',str(len(target)))


def save_gh1(source, edited_archive, destination, projection, applied):
    original = gh1_tree(source)
    edited = ET.fromstring(edited_archive.Serialize_Xml().encode('utf-8'))
    old_objects = group_nodes(original)
    new_objects = dict((identity(b),b) for b in group_nodes(edited).find('chunks'))
    blobs = old_objects.find('chunks')
    icons = set(applied.get('icon_components',[]))
    for blob in list(blobs):
        oid = identity(blob)
        old = container(blob)
        if oid not in new_objects:
            if blob.find("./items/item[@name='Name']").text != 'Group': raise ValueError('Missing GH1 object '+oid)
            blobs.remove(blob)
            continue
        donor = container(new_objects.pop(oid))
        fields = ['NickName','Hidden','ListMode']
        if oid in icons: fields.append('IconDisplay')
        sync_fields(old.find('items'),donor.find('items'),fields)
        if blob.find("./items/item[@name='Name']").text=='Group':
            sync_fields(old.find('items'),donor.find('items'),['Colour'])
            if oid in applied['expanded']:
                items = old.find('items')
                existing = len(items.findall("item[@name='ID']"))
                for index,member in enumerate(applied['expanded'][oid],existing):
                    ET.SubElement(items,'item',{'name':'ID','index':str(index),'type_name':'gh_guid','type_code':'9'}).text=member
                items.find("item[@name='ID_Count']").text=str(existing+len(applied['expanded'][oid]))
                items.set('count',str(len(items)))
        # Preserve scripts, trees, persistent inputs, images and other custom chunks.
        # Updating only drawing coordinates also preserves custom attribute settings.
        def copy_geometry(target, template):
            for geom in template.findall("./chunks/chunk[@name='Attributes']"):
                attrs = target.find("./chunks/chunk[@name='Attributes']/items")
                if attrs is not None:
                    sync_fields(attrs,geom.find('items'),['Bounds','Pivot'])
            for param in template.findall('./chunks/chunk'):
                if param.get('name') not in ('param_input','param_output','ParameterData','InputParam','OutputParam'): continue
                match = next((node for node in target.findall('./chunks/chunk') if
                              (node.get('name'),node.get('index'))==(param.get('name'),param.get('index'))),None)
                if match is not None: copy_geometry(match,param)
        copy_geometry(old,donor)
    for blob in new_objects.values():
        if blob.find("./items/item[@name='Name']").text != 'Group': raise ValueError('Unexpected new GH1 component')
        blobs.append(blob)
    for index, blob in enumerate(blobs): blob.set('index',str(index))
    blobs.set('count',str(len(blobs)))
    old_objects.find("./items/item[@name='ObjectCount']").text = str(len(blobs))
    settings = original.find(".//chunk[@name='DefinitionProperties']/chunks/chunk[@name='Projection']/items")
    for name,value in [('Target/X',projection[0]),('Target/Y',projection[1]),('Zoom',projection[2])]:
        fields = name.split('/')
        xp = "item[@name='%s']" % fields[0]
        if len(fields)>1: xp += '/' + fields[1]
        settings.find(xp).text = str(value)
    data = GH_Archive()
    if not data.Deserialize_Xml(ET.tostring(original,encoding='utf-8').decode('utf-8')): raise IOError('GH1 XML rejected')
    if not data.WriteToFile(destination,True,False): raise IOError('GH1 archive could not be written')
    check = GH_Archive()
    def content(node):
        if node.tag=='bitmap':
            # GH_IO re-encodes Drawing.Bitmap metadata (including DPI) on save.
            # Compare decoded ARGB pixels; raw byte-array assets are still exact.
            from System.Drawing import Bitmap, Rectangle
            from System.Drawing.Imaging import ImageLockMode, PixelFormat
            from System.Runtime.InteropServices import Marshal
            stream = System.IO.MemoryStream(System.Convert.FromBase64String(node.text))
            bmp = Bitmap(stream)
            try:
                bits = bmp.LockBits(Rectangle(0,0,bmp.Width,bmp.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb)
                try:
                    digest = hashlib.sha256()
                    row = System.Array.CreateInstance(System.Byte,4*bmp.Width)
                    for y in range(bmp.Height):
                        Marshal.Copy(System.IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,len(row))
                        digest.update(bytearray(row))
                    return ('bitmap',bmp.Width,bmp.Height,digest.hexdigest())
                finally: bmp.UnlockBits(bits)
            finally: bmp.Dispose(); stream.Dispose()
        text = node.text if not len(node) else None
        return (node.tag,tuple(sorted(node.attrib.items())),text or '',
                sorted(content(child) for child in node))
    if not check.ReadFromFile(destination) or content(ET.fromstring(data.Serialize_Xml().encode('utf-8'))) != content(gh1_tree(destination)):
        raise ValueError('Saved GH1 archive differs from the intended edit')


def digest(stream):
    from System.Security.Cryptography import SHA256
    algorithm = SHA256.Create()
    try: return System.BitConverter.ToString(algorithm.ComputeHash(stream))
    finally: algorithm.Dispose()


def retain_assets(source, output):
    original, edited = ZipFile.OpenRead(source), ZipFile.Open(output,ZipArchiveMode.Update)
    try:
        for entry in original.Entries:
            if entry.FullName in ('Document.root','canvas.png','version'): continue
            old = edited.GetEntry(entry.FullName)
            if old is not None: old.Delete()
            src, dst = entry.Open(), edited.CreateEntry(entry.FullName).Open()
            try: src.CopyTo(dst)
            finally: src.Dispose(); dst.Dispose()
    finally: edited.Dispose(); original.Dispose()


def retain_gh2_saved_options(source, output):
    """Keep archived preview flags, list selections, and curve bytes on the review copy."""
    def read(archive):
        stream = archive.GetEntry('Document.root').Open()
        try: return IO.ReadNodeFromStream(stream,None)
        finally: stream.Dispose()

    def objects(root):
        container = next(n for n in root.Nodes if str(n.Name)=='Objects')
        for blob in container.Nodes:
            obj = next(n for n in blob.Nodes if str(n.Name)=='obj')
            yield next(str(i.Value.RawData) for i in obj.Items if str(i.Name)=='id'),obj

    def retain_curves(before, after):
        old_fields = {unicode(i.Name):i for i in before.Items}
        new_fields = {unicode(i.Name):i for i in after.Items}
        tag = u'\u03c4'
        if tag in old_fields and tag in new_fields and not list(before.Nodes) and not list(after.Nodes):
            old_type = unicode(old_fields[tag].Value.RawData).split(', ')[:2]
            new_type = unicode(new_fields[tag].Value.RawData).split(', ')[:2]
            if old_type == new_type and old_type in (
                ['Rhino.Geometry.PolylineCurve','RhinoCommon'],
                ['Rhino.Geometry.ArcCurve','RhinoCommon']
            ):
                fields = [key for key in old_fields if re.match(u'^\u03b9#\d+$',key)]
                if len(fields) == 1 and fields[0] in new_fields and set(old_fields) == set(new_fields):
                    key = fields[0]
                    if str(old_fields[key].Value.Type) == str(new_fields[key].Value.Type) == 'Byte':
                        after.ReplaceItem(old_fields[key])
                        return True
        old_children = list(before.Nodes)
        new_children = list(after.Nodes)
        if [unicode(n.Name) for n in old_children] != [unicode(n.Name) for n in new_children]:
            return False
        changed = False
        for old_child,new_child in zip(old_children,new_children):
            changed = retain_curves(old_child,new_child) or changed
        return changed

    original, edited = ZipFile.OpenRead(source), ZipFile.Open(output,ZipArchiveMode.Update)
    try:
        saved = dict(objects(read(original)))
        root = read(edited)
        changed = False
        for oid,obj in objects(root):
            if oid not in saved: continue
            changed = retain_curves(saved[oid],obj) or changed
            previous = {str(i.Name):i for i in saved[oid].Items}
            current = {str(i.Name):i for i in obj.Items}
            for name in ('HighResolutionPreview','ListSelection'):
                if name in previous:
                    old = previous[name]
                    if name in current:
                        obj.ReplaceItem(old)
                    else:
                        obj.AddItem(old)
                    changed = True
        if changed:
            encoded = IO.WriteNodeToByteArray(root,None)
            edited.GetEntry('Document.root').Delete()
            stream = edited.CreateEntry('Document.root').Open()
            try: stream.Write(encoded,0,encoded.Length)
            finally: stream.Dispose()
    finally: edited.Dispose(); original.Dispose()


def gh2_content(path, applied):
    archive = ZipFile.OpenRead(path)
    try:
        assets = {}
        for entry in archive.Entries:
            if entry.FullName in ('Document.root','canvas.png','version'): continue
            s = entry.Open()
            try: assets[entry.FullName] = digest(s)
            finally: s.Dispose()
        stream = archive.GetEntry('Document.root').Open()
        try: root = IO.ReadNodeFromStream(stream,None)
        finally: stream.Dispose()
    finally: archive.Dispose()
    def value(x):
        if isinstance(x,System.Array):
            if x.GetType().GetElementType().FullName=='System.Byte':
                return hashlib.sha256(bytearray(x)).hexdigest()
            return tuple(value(v) for v in x)
        return unicode(x)
    def items(node):
        fields = {}
        for item in node.Items:
            name = unicode(item.Name)
            data = value(item.Value.RawData)
            # Rhino and Grasshopper rewrite assembly versions in native type tags on save.
            # Keep comparing the type identity and all serialized values.
            if re.match(u'^\u03c4(?:#\d+)?$', name) and isinstance(data, basestring):
                data = re.sub(r'^(Rhino\.Geometry\.[\w.]+, RhinoCommon), Version=\d+(?:\.\d+){3}(, Culture=neutral, PublicKeyToken=552281e97c755530)$',
                              r'\1\2', data)
                data = re.sub(r'^(Grasshopper2\.Types\.[\w.]+, Grasshopper2), Version=\d+(?:\.\d+){3}(, Culture=neutral, PublicKeyToken=null)$',
                              r'\1\2', data)
            fields[name] = (str(item.Value.Type),data)
        return fields
    def canonical(node, oid, owner=False):
        name = str(node.Name)
        values = items(node)
        if name=='CustomValues':
            count = int(values.get('Count',('',0))[1])
            fields = {}
            for n in range(count):
                key = values['Key#'+str(n)][1]
                if key not in ('Attr.Bounds','Attr.Pivot','Attr.Size','HostingWidth','VerticalUnits'):
                    fields[key] = (values['Typ#'+str(n)],values['Val#'+str(n)])
            values = fields
        if owner:
            # The native graph mapper stores its canvas origin before its size
            # and domain. Only the origin changes when this widget is moved.
            if values.get('__ioid',('',None))[1]=='00000000-8f4b-4e01-b16b-9f2b8e2a010a' and 'Frame' in values:
                typ,frame=values['Frame']
                if typ=='Float64' and len(frame)==8: values['Frame']=(typ,frame[2:])
            for key in ('UserName','Display','GroupColour','Mode'): values.pop(key,None)
            if oid in applied['expanded'] and 'Content' in values:
                typ, members = values['Content']
                values['Content'] = (typ,tuple(i for i in members if i not in applied['expanded'][oid]))
        if name=='obj' and 'kind' in values and owner: values.pop('kind')
        if name=='Inputs' and oid in applied.get('run_ports',{}):
            if 'Ids' in values:
                typ, ids = values['Ids']
                values['Ids'] = (typ,tuple(i for i in ids if i!=applied['run_ports'][oid]))
        child_id = values.get('id',('',oid))[1]
        return (name,values,[canonical(n,child_id) for n in node.Nodes])
    objects = next(n for n in root.Nodes if str(n.Name)=='Objects')
    payload = {}
    for blob in objects.Nodes:
        obj = next(n for n in blob.Nodes if str(n.Name)=='obj')
        oid = items(obj)['id'][1]
        if oid not in applied['new'] and oid not in applied['removed']:
            payload[oid] = canonical(obj,oid,True)
    return payload,assets

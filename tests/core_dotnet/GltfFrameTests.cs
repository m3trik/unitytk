using NUnit.Framework;

namespace M3trik.Unitytk.Core.Tests
{
    /// <summary>
    /// glTF's frame as Unity's model import lands a delivery (<see cref="GltfFrame"/>):
    /// the mirror of every point, direction and rotation, the texture transform's
    /// origin, and what the import's scale makes of a record's lengths.
    /// </summary>
    public class GltfFrameTests
    {
        const double Tol = 1e-12;

        [Test]
        public void A_centimeter_file_at_the_defaults_lands_a_meter_as_one()
        {
            GltfFrame f = GltfFrame.Default;
            Assert.That(f.Meters(1.0), Is.EqualTo(1.0).Within(Tol), "a meter of a record");
            Assert.That(f.Length(1.0), Is.EqualTo(1.0).Within(Tol), "a local: the file's value x 0.01");
            Assert.That(f.FileUnitLength, Is.EqualTo(0.01).Within(Tol), "a centimeter of the file");
        }

        [Test]
        public void The_scale_factor_scales_every_length()
        {
            var f = new GltfFrame(true, 0.01, 2.0);
            Assert.That(f.Meters(1.0), Is.EqualTo(2.0).Within(Tol));
            Assert.That(f.Length(1.0), Is.EqualTo(2.0).Within(Tol));
        }

        [Test]
        public void With_convert_units_off_a_meter_lands_as_so_many_of_the_files_units()
        {
            // Unity lands a file unit as the Scale Factor then: a meter of the record is
            // 1 / (the file's unit) of them, the unit its header states (a meter record read as one
            // file unit would land 100 times small in a centimeter file).
            var cm = new GltfFrame(false, 0.01, 1.0);
            Assert.That(cm.Meters(1.0), Is.EqualTo(100.0).Within(Tol), "a meter is 100 of a centimeter file's units");
            Assert.That(cm.Length(1.0), Is.EqualTo(100.0).Within(Tol));
            var m = new GltfFrame(false, 1.0, 3.0);
            Assert.That(m.Meters(2.0), Is.EqualTo(6.0).Within(Tol), "two meters of a meter file at Scale Factor 3");
            Assert.That(m.FileUnitLength, Is.EqualTo(3.0).Within(Tol));
        }

        [Test]
        public void A_meter_is_a_meter_whatever_the_files_unit_and_a_local_is_its_value_read_as_centimeters()
        {
            // A meter file: a world meter lands as 1; glTF's frame reads a local's own
            // value 1 as 0.01, which Unity lands as 1.
            var m = new GltfFrame(true, 1.0, 1.0);
            Assert.That(m.Meters(1.0), Is.EqualTo(1.0).Within(Tol));
            Assert.That(m.Length(0.01), Is.EqualTo(1.0).Within(Tol));
        }

        [Test]
        public void A_frame_left_unset_is_the_default_frame()
        {
            // A struct's default skips its constructor: it must not land every length at 0.
            GltfFrame unset = default;
            Assert.That(unset.ConvertsUnits, Is.True);
            Assert.That(unset.FileScale, Is.EqualTo(0.01));
            Assert.That(unset.GlobalScale, Is.EqualTo(1.0));
            Assert.That(unset.Meters(1.0), Is.EqualTo(GltfFrame.Default.Meters(1.0)).Within(Tol));
            Assert.That(unset.Length(1.0), Is.EqualTo(1.0).Within(Tol));
        }

        [Test]
        public void A_scale_unity_never_states_reads_as_one()
        {
            var f = new GltfFrame(true, 0.0, double.NaN);
            Assert.That(f.FileScale, Is.EqualTo(1.0));
            Assert.That(f.GlobalScale, Is.EqualTo(1.0));
            Assert.That(f.Length(1.0), Is.EqualTo(100.0).Within(Tol));
        }

        [Test]
        public void Points_directions_and_rotations_mirror_x()
        {
            Assert.That(GltfFrame.Default.Point(new[] { 1.0, 2.0, 3.0 }), Is.EqualTo(new[] { -1.0, 2.0, 3.0 }));
            Assert.That(GltfFrame.Default.Direction(new[] { 0.6, -0.8, 0.0 }), Is.EqualTo(new[] { -0.6, -0.8, 0.0 }));
            Assert.That(GltfFrame.Default.Rotation(new[] { 0.1, 0.2, 0.3, 0.9 }), Is.EqualTo(new[] { 0.1, -0.2, -0.3, 0.9 }));
            var (x, y, z) = GltfFrame.Default.Point(1.0, 2.0, 3.0);
            Assert.That((x, y, z), Is.EqualTo((-1.0, 2.0, 3.0)));
            var (qx, qy, qz, qw) = GltfFrame.Default.Rotation(0.1, 0.2, 0.3, 0.9);
            Assert.That((qx, qy, qz, qw), Is.EqualTo((0.1, -0.2, -0.3, 0.9)));
        }

        [Test]
        public void An_import_that_mirrors_z_lands_them_as_the_other_turned_half_way_about_up()
        {
            var turned = new GltfFrame(true, 0.01, 1.0, turned: true);
            Assert.That(turned.Turned && !GltfFrame.Default.Turned && !default(GltfFrame).Turned, Is.True);
            Assert.That(turned.Point(new[] { 1.0, 2.0, 3.0 }), Is.EqualTo(new[] { 1.0, 2.0, -3.0 }));
            Assert.That(turned.Direction(new[] { 0.6, -0.8, 0.0 }), Is.EqualTo(new[] { 0.6, -0.8, 0.0 }));
            Assert.That(turned.Rotation(new[] { 0.1, 0.2, 0.3, 0.9 }), Is.EqualTo(new[] { -0.1, -0.2, 0.3, 0.9 }));
            Assert.That(turned.Meters(1.0), Is.EqualTo(1.0).Within(Tol), "lengths are the same");
        }

        [Test]
        public void A_texture_transforms_offset_moves_to_unitys_bottom_left_origin()
        {
            // glTF's UV origin is the image's top left, Unity's its bottom left.
            Assert.That(GltfFrame.TextureOffset(0.25, 0.5, 0.5), Is.EqualTo((0.25, 0.0)));
            Assert.That(GltfFrame.TextureOffset(0.25, 0.0, 0.5), Is.EqualTo((0.25, 0.5)), "the top half lands on top");
            Assert.That(GltfFrame.TextureOffset(0.0, 0.0, 1.0), Is.EqualTo((0.0, 0.0)), "the identity stays");
        }
    }
}

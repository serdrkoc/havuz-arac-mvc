using System;
using System.Collections.Generic;
using HavuzArac.Models.Varliklar;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Data;

public partial class HavuzAracContext : DbContext
{
    public HavuzAracContext(DbContextOptions<HavuzAracContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Arac> Arac { get; set; }

    public virtual DbSet<Atama> Atama { get; set; }

    public virtual DbSet<Fotograf> Fotograf { get; set; }

    public virtual DbSet<Kullanici> Kullanici { get; set; }

    public virtual DbSet<Musaitsizlik> Musaitsizlik { get; set; }

    public virtual DbSet<Rol> Rol { get; set; }

    public virtual DbSet<SifreSifirlama> SifreSifirlama { get; set; }

    public virtual DbSet<Tutanak> Tutanak { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Arac>(entity =>
        {
            entity.HasIndex(e => e.Plaka, "UQ_Arac_Plaka").IsUnique();

            entity.HasIndex(e => e.Aktif, "UX_Arac_TekAktif")
                .IsUnique()
                .HasFilter("([Aktif]=(1))");

            entity.Property(e => e.Aktif).HasDefaultValue(true, "DF_Arac_Aktif");
            entity.Property(e => e.MarkaModel).HasMaxLength(100);
            entity.Property(e => e.Plaka).HasMaxLength(15);
        });

        modelBuilder.Entity<Atama>(entity =>
        {
            entity.HasIndex(e => e.HaftaBaslangic, "UQ_Atama_HaftaBaslangic").IsUnique();

            entity.Property(e => e.Durum)
                .HasMaxLength(15)
                .IsUnicode(false)
                .HasDefaultValue("Planlandi", "DF_Atama_Durum");
            entity.Property(e => e.HaftaBaslangic).HasPrecision(0);
            entity.Property(e => e.HaftaBitis).HasPrecision(0);
            entity.Property(e => e.TakasAciklama).HasMaxLength(500);
            entity.Property(e => e.TakasNedeni)
                .HasMaxLength(15)
                .IsUnicode(false);

            entity.HasOne(d => d.FiiliSurucu).WithMany(p => p.AtamaFiiliSurucu)
                .HasForeignKey(d => d.FiiliSurucuId)
                .HasConstraintName("FK_Atama_FiiliSurucu");

            entity.HasOne(d => d.PlanlananSurucu).WithMany(p => p.AtamaPlanlananSurucu)
                .HasForeignKey(d => d.PlanlananSurucuId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Atama_PlanlananSurucu");

            entity.HasOne(d => d.TakasAtama).WithMany(p => p.InverseTakasAtama)
                .HasForeignKey(d => d.TakasAtamaId)
                .HasConstraintName("FK_Atama_TakasAtama");
        });

        modelBuilder.Entity<Fotograf>(entity =>
        {
            entity.HasIndex(e => new { e.TutanakId, e.Konum }, "UX_Fotograf_TutanakKonum")
                .IsUnique()
                .HasFilter("([Konum]<>'hasar')");

            entity.Property(e => e.IcerikTuru)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.Konum)
                .HasMaxLength(20)
                .IsUnicode(false);
            entity.Property(e => e.Sha256)
                .HasMaxLength(64)
                .IsUnicode(false)
                .IsFixedLength();
            entity.Property(e => e.YuklemeTarihi).HasPrecision(0);

            entity.HasOne(d => d.Tutanak).WithMany(p => p.Fotograf)
                .HasForeignKey(d => d.TutanakId)
                .HasConstraintName("FK_Fotograf_Tutanak");
        });

        modelBuilder.Entity<Kullanici>(entity =>
        {
            entity.HasIndex(e => e.Eposta, "UQ_Kullanici_Eposta").IsUnique();

            entity.Property(e => e.AdSoyad).HasMaxLength(100);
            entity.Property(e => e.Aktif).HasDefaultValue(true, "DF_Kullanici_Aktif");
            entity.Property(e => e.Eposta).HasMaxLength(256);
            entity.Property(e => e.KayitTarihi).HasPrecision(0);
            entity.Property(e => e.SifreHash).HasMaxLength(256);
            entity.Property(e => e.SonGirisTarihi).HasPrecision(0);

            entity.HasOne(d => d.Rol).WithMany(p => p.Kullanici)
                .HasForeignKey(d => d.RolId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Kullanici_Rol");
        });

        modelBuilder.Entity<Musaitsizlik>(entity =>
        {
            entity.HasIndex(e => new { e.KullaniciId, e.BaslangicTarihi }, "IX_Musaitsizlik_Kullanici");

            entity.Property(e => e.Aciklama).HasMaxLength(500);
            entity.Property(e => e.Neden)
                .HasMaxLength(15)
                .IsUnicode(false);
            entity.Property(e => e.OlusturmaTarihi).HasPrecision(0);

            entity.HasOne(d => d.Kullanici).WithMany(p => p.Musaitsizlik)
                .HasForeignKey(d => d.KullaniciId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Musaitsizlik_Kullanici");
        });

        modelBuilder.Entity<Rol>(entity =>
        {
            entity.HasIndex(e => e.Kod, "UQ_Rol_Kod").IsUnique();

            entity.Property(e => e.Ad).HasMaxLength(50);
            entity.Property(e => e.Kod)
                .HasMaxLength(20)
                .IsUnicode(false);
        });

        modelBuilder.Entity<SifreSifirlama>(entity =>
        {
            entity.HasIndex(e => new { e.KullaniciId, e.OlusturmaTarihi }, "IX_SifreSifirlama_Kullanici");

            entity.HasIndex(e => e.AnahtarOzeti, "UQ_SifreSifirlama_AnahtarOzeti").IsUnique();

            entity.Property(e => e.AnahtarOzeti)
                .HasMaxLength(64)
                .IsUnicode(false)
                .IsFixedLength();
            entity.Property(e => e.KullanimTarihi).HasPrecision(0);
            entity.Property(e => e.OlusturmaTarihi).HasPrecision(0);
            entity.Property(e => e.SonGecerlilik).HasPrecision(0);

            entity.HasOne(d => d.Kullanici).WithMany(p => p.SifreSifirlama)
                .HasForeignKey(d => d.KullaniciId)
                .HasConstraintName("FK_SifreSifirlama_Kullanici");
        });

        modelBuilder.Entity<Tutanak>(entity =>
        {
            entity.HasIndex(e => e.AtamaId, "IX_Tutanak_Atama");

            entity.HasIndex(e => e.TutanakNo, "UQ_Tutanak_TutanakNo").IsUnique();

            entity.Property(e => e.DevirTarihi).HasPrecision(0);
            entity.Property(e => e.DevralanOnayTarihi).HasPrecision(0);
            entity.Property(e => e.DevredenOnayTarihi).HasPrecision(0);
            entity.Property(e => e.Durum)
                .HasMaxLength(15)
                .IsUnicode(false)
                .HasDefaultValue("OnayBekliyor", "DF_Tutanak_Durum");
            entity.Property(e => e.DuzeltmeGerekcesi).HasMaxLength(500);
            entity.Property(e => e.HasarAciklama).HasMaxLength(1000);
            entity.Property(e => e.KayitZamani).HasPrecision(0);
            entity.Property(e => e.Notlar).HasMaxLength(1000);
            entity.Property(e => e.TemizlikDurumu)
                .HasMaxLength(20)
                .IsUnicode(false);
            entity.Property(e => e.Tip)
                .HasMaxLength(10)
                .IsUnicode(false);
            entity.Property(e => e.YakitSeviyesi)
                .HasMaxLength(10)
                .IsUnicode(false);

            entity.HasOne(d => d.Arac).WithMany(p => p.Tutanak)
                .HasForeignKey(d => d.AracId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Tutanak_Arac");

            entity.HasOne(d => d.Atama).WithMany(p => p.Tutanak)
                .HasForeignKey(d => d.AtamaId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Tutanak_Atama");

            entity.HasOne(d => d.Devralan).WithMany(p => p.TutanakDevralan)
                .HasForeignKey(d => d.DevralanId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Tutanak_Devralan");

            entity.HasOne(d => d.Devreden).WithMany(p => p.TutanakDevreden)
                .HasForeignKey(d => d.DevredenId)
                .HasConstraintName("FK_Tutanak_Devreden");

            entity.HasOne(d => d.DuzeltilenTutanak).WithMany(p => p.InverseDuzeltilenTutanak)
                .HasForeignKey(d => d.DuzeltilenTutanakId)
                .HasConstraintName("FK_Tutanak_Duzeltilen");

            entity.HasOne(d => d.Olusturan).WithMany(p => p.TutanakOlusturan)
                .HasForeignKey(d => d.OlusturanId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Tutanak_Olusturan");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
